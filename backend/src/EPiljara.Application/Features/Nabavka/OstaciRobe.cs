using EPiljara.Application.Common.Interfaces;
using EPiljara.Application.Features.Korpice;
using EPiljara.Domain.Common;
using EPiljara.Domain.Entities;
using EPiljara.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Unit = MediatR.Unit;

namespace EPiljara.Application.Features.Nabavka;

/// <summary>
/// Ostatak robe poslije dostava (<see cref="OstatakRobe"/>): kad se sve razveze, admin upiše šta je
/// ostalo. Sljedeće sedmice nabavka to prikazuje uz napomenu da se roba pregleda — uredna umanjuje
/// nabavku, neuredna se otpiše.
/// </summary>
public record UnosOstatkaDto
{
    public int Godina { get; init; }
    public int Sedmica { get; init; }
    /// <summary>Narudžbe te sedmice koje još nisu ni isporučene, ni neuspjele, ni otkazane — dok ih ima, nije sve razvezeno.</summary>
    public int Neisporuceno { get; init; }
    /// <summary>Sedmica čiju nabavku ostatak umanjuje.</summary>
    public int SljedecaGodina { get; init; }
    public int SljedecaSedmica { get; init; }
    public DateTime? UpisanoAt { get; init; }
    public IReadOnlyList<StavkaUnosaOstatkaDto> Stavke { get; init; } = [];
}

public record StavkaUnosaOstatkaDto
{
    public Guid ProductId { get; init; }
    public string Artikal { get; init; } = string.Empty;
    public string Jedinica { get; init; } = "kom";
    /// <summary>Koliko je te sedmice išlo kupcima (korpice + Špajz).</summary>
    public decimal Isporuceno { get; init; }
    /// <summary>Zbir „primljeno" sa otkupnih listova te sedmice; null kad ništa nije upisano.</summary>
    public decimal? Primljeno { get; init; }
    /// <summary>Upotrebljivi ostatak prethodne sedmice koji je ušao u ovu.</summary>
    public decimal OdRanije { get; init; }
    /// <summary>Predlog: primljeno + od ranije − isporučeno (≥ 0); null bez primljenog.</summary>
    public decimal? Predlog { get; init; }
    /// <summary>Upisani ostatak; null = još nije upisan.</summary>
    public decimal? Ostalo { get; init; }
    public decimal Otpisano { get; init; }
    public DateTime? ProvjerenoAt { get; init; }
}

public static class OstatakPravila
{
    public static decimal Zaokruzi(decimal x) => Math.Round(x, 3, MidpointRounding.AwayFromZero);

    /// <summary>Promjena ostatka mijenja nabavku sljedeće sedmice — njeni otkupni listovi više ne važe.</summary>
    public static Task OznaciSljedecuAsync(IAppDbContext db, int godina, int sedmica, CancellationToken ct)
    {
        var (g, s) = SedmicaHelper.Pomjeri(godina, sedmica, 1);
        return OtkupniListPravila.OznaciZastaroAsync(db, g, s, ct);
    }
}

/* ---------- unos ---------- */

public record GetUnosOstatkaQuery(int Godina, int Sedmica) : IRequest<UnosOstatkaDto>;

public class GetUnosOstatkaHandler(IAppDbContext db, IOptions<KorpiceOpcije> opcije)
    : IRequestHandler<GetUnosOstatkaQuery, UnosOstatkaDto>
{
    public async Task<UnosOstatkaDto> Handle(GetUnosOstatkaQuery q, CancellationToken ct)
    {
        var lista = await new GetPakerskaListaHandler(db, opcije).Handle(new GetPakerskaListaQuery(q.Godina, q.Sedmica), ct);
        var upisani = await db.OstaciRobe.AsNoTracking()
            .Where(o => o.Godina == q.Godina && o.Sedmica == q.Sedmica)
            .ToDictionaryAsync(o => o.ProductId, ct);
        var primljeno = (await db.OtkupniListStavke.AsNoTracking()
                .Where(s => s.Primljeno != null
                            && db.OtkupniListovi.Any(l => l.Id == s.OtkupniListId && l.Godina == q.Godina && l.Sedmica == q.Sedmica))
                .Select(s => new { s.ProductId, Primljeno = s.Primljeno!.Value })
                .ToListAsync(ct))
            .GroupBy(s => s.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(s => s.Primljeno));
        var neisporuceno = await db.Orders.CountAsync(o => o.Godina == q.Godina && o.Sedmica == q.Sedmica
            && o.Status != OrderStatus.Delivered && o.Status != OrderStatus.FailedDelivery
            && o.Status != OrderStatus.Cancelled, ct);

        var izListe = lista.Stavke.Select(s =>
        {
            upisani.TryGetValue(s.ProductId, out var u);
            decimal? pr = primljeno.TryGetValue(s.ProductId, out var p) ? p : null;
            return new StavkaUnosaOstatkaDto
            {
                ProductId = s.ProductId,
                Artikal = s.Artikal,
                Jedinica = s.Jedinica,
                Isporuceno = s.Kolicina,
                Primljeno = pr,
                OdRanije = s.OdOstatka,
                Predlog = pr is null ? null : OstatakPravila.Zaokruzi(Math.Max(0m, pr.Value + s.OdOstatka - s.Kolicina)),
                Ostalo = u?.Kolicina,
                Otpisano = u?.Otpisano ?? 0m,
                ProvjerenoAt = u?.ProvjerenoAt,
            };
        }).ToList();
        // Upisan ostatak artikla kojeg više nema u narudžbama te sedmice (admin ga je izbacio) ostaje vidljiv.
        var ostali = upisani.Values
            .Where(u => izListe.All(s => s.ProductId != u.ProductId))
            .Select(u => new StavkaUnosaOstatkaDto
            {
                ProductId = u.ProductId,
                Artikal = u.Naziv,
                Jedinica = u.Jedinica.ToApi(),
                Ostalo = u.Kolicina,
                Otpisano = u.Otpisano,
                ProvjerenoAt = u.ProvjerenoAt,
            });

        var (sg, ss) = SedmicaHelper.Pomjeri(q.Godina, q.Sedmica, 1);
        return new UnosOstatkaDto
        {
            Godina = q.Godina,
            Sedmica = q.Sedmica,
            Neisporuceno = neisporuceno,
            SljedecaGodina = sg,
            SljedecaSedmica = ss,
            UpisanoAt = upisani.Count == 0 ? null : upisani.Values.Max(u => u.UpisanoAt),
            Stavke = izListe.Concat(ostali)
                .OrderBy(s => s.Artikal, StringComparer.Create(new System.Globalization.CultureInfo("sr-Latn"), true))
                .ToList(),
        };
    }
}

public record OstatakStavkaInput(Guid ProductId, decimal? Kolicina);
public record SacuvajOstatakInput(IReadOnlyList<OstatakStavkaInput> Stavke);

/// <summary>
/// Upisuje ostatak sedmice. Šalju se svi redovi forme: broj = toliko je ostalo (0 = ništa),
/// null = nije upisano (briše raniji upis). Promijenjena količina poništava raniji pregled.
/// </summary>
public record SacuvajOstatakCommand(int Godina, int Sedmica, SacuvajOstatakInput Input) : IRequest<UnosOstatkaDto>;

public class SacuvajOstatakValidator : AbstractValidator<SacuvajOstatakCommand>
{
    public SacuvajOstatakValidator()
    {
        RuleFor(x => x.Sedmica).InclusiveBetween(1, 53);
        RuleFor(x => x.Input.Stavke).NotNull().OverridePropertyName("stavke");
        RuleForEach(x => x.Input.Stavke).Must(s => s.Kolicina is null or >= 0)
            .OverridePropertyName("stavke").WithMessage("Ostatak ne može biti negativan.");
        RuleFor(x => x.Input.Stavke).Must(s => s.Select(x => x.ProductId).Distinct().Count() == s.Count)
            .OverridePropertyName("stavke").WithMessage("Artikal je dva puta u listi.");
    }
}

public class SacuvajOstatakHandler(IAppDbContext db, IOptions<KorpiceOpcije> opcije)
    : IRequestHandler<SacuvajOstatakCommand, UnosOstatkaDto>
{
    public async Task<UnosOstatkaDto> Handle(SacuvajOstatakCommand c, CancellationToken ct)
    {
        var idjevi = c.Input.Stavke.Select(s => s.ProductId).ToList();
        var artikli = await db.Products.IgnoreQueryFilters()
            .Where(p => idjevi.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        if (artikli.Count != idjevi.Count)
            throw new DomainException("Nepoznat artikal u ostatku.", "invalid_reference");

        var postojeci = await db.OstaciRobe
            .Where(o => o.Godina == c.Godina && o.Sedmica == c.Sedmica && idjevi.Contains(o.ProductId))
            .ToDictionaryAsync(o => o.ProductId, ct);
        var sada = DateTime.UtcNow;
        var promjena = false;

        foreach (var s in c.Input.Stavke)
        {
            postojeci.TryGetValue(s.ProductId, out var o);
            if (s.Kolicina is not decimal kolicina)
            {
                if (o is not null) { db.OstaciRobe.Remove(o); promjena = true; }
                continue;
            }
            kolicina = OstatakPravila.Zaokruzi(kolicina);
            var p = artikli[s.ProductId];
            if (o is null)
            {
                db.OstaciRobe.Add(new OstatakRobe
                {
                    Godina = c.Godina, Sedmica = c.Sedmica, ProductId = p.Id,
                    Naziv = p.Name, Jedinica = p.Unit, Kolicina = kolicina, UpisanoAt = sada,
                });
                promjena = true;
            }
            else if (o.Kolicina != kolicina)
            {
                o.Kolicina = kolicina;
                o.Naziv = p.Name;
                o.UpisanoAt = sada;
                // Druga količina je druga roba za pregled.
                o.Otpisano = 0m;
                o.ProvjerenoAt = null;
                promjena = true;
            }
        }

        if (promjena) await OstatakPravila.OznaciSljedecuAsync(db, c.Godina, c.Sedmica, ct);
        await db.SaveChangesAsync(ct);
        return await new GetUnosOstatkaHandler(db, opcije).Handle(new GetUnosOstatkaQuery(c.Godina, c.Sedmica), ct);
    }
}

/* ---------- pregled ---------- */

/// <summary>Pregled ostatka pred dalju distribuciju: <paramref name="Otpisano"/> = 0 je „uredno", do cijele količine.</summary>
public record PregledOstatkaInput(decimal Otpisano);

public record PregledajOstatakCommand(Guid Id, PregledOstatkaInput Input) : IRequest<Unit>;

public class PregledajOstatakValidator : AbstractValidator<PregledajOstatakCommand>
{
    public PregledajOstatakValidator() =>
        RuleFor(x => x.Input.Otpisano).GreaterThanOrEqualTo(0).OverridePropertyName("otpisano")
            .WithMessage("Otpis ne može biti negativan.");
}

public class PregledajOstatakHandler(IAppDbContext db) : IRequestHandler<PregledajOstatakCommand, Unit>
{
    public async Task<Unit> Handle(PregledajOstatakCommand c, CancellationToken ct)
    {
        var o = await db.OstaciRobe.FirstOrDefaultAsync(x => x.Id == c.Id, ct)
            ?? throw new NotFoundException("Ostatak nije pronađen.");
        var otpisano = OstatakPravila.Zaokruzi(c.Input.Otpisano);
        if (otpisano > o.Kolicina)
            throw new DomainException($"Ne može se otpisati više nego što je ostalo ({o.Kolicina}).", "otpis_veci_od_ostatka");

        if (o.Otpisano != otpisano) await OstatakPravila.OznaciSljedecuAsync(db, o.Godina, o.Sedmica, ct);
        o.Otpisano = otpisano;
        o.ProvjerenoAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
