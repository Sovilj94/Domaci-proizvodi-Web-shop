using System.Globalization;
using EPiljara.Application.Common.Interfaces;
using EPiljara.Application.DTOs;
using EPiljara.Application.Features.Korpice;
using EPiljara.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EPiljara.Application.Features.Admin;

/// <summary>
/// Šta admin treba da uradi — početni ekran panela i brojke uz stavke menija. Svaki zadatak
/// nosi link na mjesto gdje se rješava; zadatak sa brojem 0 se ne vraća.
/// </summary>
public record GetAdminZadaciQuery : IRequest<AdminZadaciDto>;

public class GetAdminZadaciHandler(IAppDbContext db, IOptions<KorpiceOpcije> opcije)
    : IRequestHandler<GetAdminZadaciQuery, AdminZadaciDto>
{
    public async Task<AdminZadaciDto> Handle(GetAdminZadaciQuery q, CancellationToken ct)
    {
        var zadaci = new List<ZadatakDto>();

        // Narudžbe se ne potvrđuju ručno (prihvaćene su čim nastanu), pa nisu zadatak.
        // Korpice: sedmica koju checkout upravo prodaje (poslije roka je to naredna).
        var (dan, vrijemeOd, cutoff) = await SedmicaHelper.UcitajRokAsync(db, opcije.Value, ct);
        var (godina, sedmica) = SedmicaHelper.SedmicaZaNarudzbu(dan, vrijemeOd, cutoff);
        var isporuka = SedmicaHelper.DatumIsporuke(godina, sedmica, dan, vrijemeOd);
        var korpice = await db.Products
            .Where(p => p.Vrsta == VrstaProizvoda.Korpica && p.IsAvailable)
            .Select(p => p.Id)
            .ToListAsync(ct);
        var sadrzaji = await db.SedmicniSadrzaji
            .Where(s => s.Godina == godina && s.Sedmica == sedmica && korpice.Contains(s.KorpicaId))
            .Select(s => s.Status)
            .ToListAsync(ct);
        var bezSadrzaja = korpice.Count - sadrzaji.Count;
        var nacrti = sadrzaji.Count(s => s == StatusSadrzaja.Nacrt);
        var neobjavljeno = bezSadrzaja + nacrti;
        if (neobjavljeno > 0)
            zadaci.Add(new ZadatakDto
            {
                Kljuc = "sadrzaj_korpica", Nivo = "hitno", Broj = neobjavljeno,
                Naslov = $"Sadržaj korpica za sedmicu {sedmica} nije objavljen ({neobjavljeno} od {korpice.Count})",
                Opis = string.Join(", ", new[] { bezSadrzaja > 0 ? $"{bezSadrzaja} bez sadržaja" : null, nacrti > 0 ? $"{nacrti} u nacrtu" : null }.OfType<string>()) + ". " +
                       $"Isporuka {isporuka.ToString("dd.MM.", CultureInfo.InvariantCulture)} — kupci ne vide šta je u kutiji dok se ne objavi.",
                // Stranica korpica bira sedmicu po datumu (?datum=), kao i ostatak admina.
                Link = $"/admin/korpice?datum={ISOWeek.ToDateTime(godina, sedmica, DayOfWeek.Thursday):yyyy-MM-dd}",
                Akcija = bezSadrzaja > 0 ? "Generiši" : "Pregledaj i objavi",
            });

        // Nabavka: od roka do dana isporuke zaključene sedmice — sve je naručeno, robu treba kupiti.
        var (gNabavke, sNabavke) = SedmicaHelper.ZaNabavku(dan, vrijemeOd, cutoff);
        var isporukaNabavke = TimeZoneInfo.ConvertTimeFromUtc(
            SedmicaHelper.DatumIsporuke(gNabavke, sNabavke, dan, vrijemeOd), SedmicaHelper.Zona);
        if (TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SedmicaHelper.Zona).Date <= isporukaNabavke.Date)
        {
            var nabavka = await new GetPakerskaListaHandler(db, opcije)
                .Handle(new GetPakerskaListaQuery(gNabavke, sNabavke), ct);
            if (nabavka.Stavke.Count > 0)
            {
                var proizvodjaca = nabavka.Stavke.Select(s => s.Proizvodjac).Distinct().Count();
                zadaci.Add(new ZadatakDto
                {
                    Kljuc = "nabavka", Nivo = "hitno", Broj = nabavka.Stavke.Count,
                    Naslov = $"Sedmica {sNabavke} je zaključena — nabavi robu ({nabavka.NabavnaVrijednost.ToString("0.00", CultureInfo.InvariantCulture)} KM)",
                    Opis = $"{Mnozina(nabavka.Stavke.Count, "artikal", "artikla", "artikala")} od " +
                           $"{Mnozina(proizvodjaca, "proizvođača", "proizvođača", "proizvođača")}, " +
                           $"isporuka {isporukaNabavke.ToString("dd.MM.", CultureInfo.InvariantCulture)}.",
                    Link = "/admin/nabavka", Akcija = "Otvori nabavku",
                });
            }

            // Ostatak prethodne sedmice ide dalje tek kad se pregleda (uredno ili otpis).
            var nepregledano = nabavka.Ostaci.Count(o => o.ProvjerenoAt is null);
            if (nepregledano > 0)
                zadaci.Add(new ZadatakDto
                {
                    Kljuc = "pregled_ostatka", Nivo = "hitno", Broj = nepregledano,
                    Naslov = Mnozina(nepregledano, "artikal je ostao", "artikla su ostala", "artikala je ostalo") +
                             $" od sedmice {nabavka.Ostaci[0].Sedmica} — pregledaj robu",
                    Opis = "Provjeri da li je roba uredna za dalju distribuciju ili je za otpis; uredna umanjuje nabavku.",
                    Link = $"/admin/nabavka?datum={isporukaNabavke:yyyy-MM-dd}", Akcija = "Pregledaj",
                });
        }

        // Kad se sve razveze: zadnja sedmica čija je isporuka prošla, a ostatak još nije upisan.
        var danas = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SedmicaHelper.Zona).Date;
        var (gRazvezeno, sRazvezeno) = danas > isporukaNabavke.Date
            ? (gNabavke, sNabavke)
            : SedmicaHelper.Pomjeri(gNabavke, sNabavke, -1);
        var narudzbeRazvezene = await db.Orders
            .Where(o => o.Godina == gRazvezeno && o.Sedmica == sRazvezeno && o.Status != OrderStatus.Cancelled)
            .Select(o => o.Status)
            .ToListAsync(ct);
        if (narudzbeRazvezene.Count > 0
            && narudzbeRazvezene.All(s => s is OrderStatus.Delivered or OrderStatus.FailedDelivery)
            && !await db.OstaciRobe.AnyAsync(o => o.Godina == gRazvezeno && o.Sedmica == sRazvezeno, ct))
        {
            var isporukaRazvezene = TimeZoneInfo.ConvertTimeFromUtc(
                SedmicaHelper.DatumIsporuke(gRazvezeno, sRazvezeno, dan, vrijemeOd), SedmicaHelper.Zona);
            zadaci.Add(new ZadatakDto
            {
                Kljuc = "upis_ostatka", Nivo = "info", Broj = 1,
                Naslov = $"Sedmica {sRazvezeno} je razvezena — upiši šta je ostalo",
                Opis = "Ostatak se pregleda i umanjuje nabavku sljedeće sedmice.",
                Link = $"/admin/nabavka?datum={isporukaRazvezene:yyyy-MM-dd}&prikaz=ostatak", Akcija = "Upiši ostatak",
            });
        }

        // Pakuje se tek zaključena narudžba — otvorena se još mijenja.
        var zaPakovanje = await db.Orders.CountAsync(
            o => o.Status == OrderStatus.Confirmed && o.ZakljucanaU != null, ct);
        if (zaPakovanje > 0)
            zadaci.Add(new ZadatakDto
            {
                Kljuc = "za_pakovanje", Nivo = "info", Broj = zaPakovanje,
                Naslov = Mnozina(zaPakovanje, "zaključena narudžba", "zaključene narudžbe", "zaključenih narudžbi") + " za pakovanje",
                Opis = "Pakerska lista i dodjela vozača.",
                Link = "/admin/pakovanje", Akcija = "Pakovanje",
            });

        // Artikli u sezoni bez zalihe — generator ih preskače, pa korpice ostaju tanje.
        var mjesec = ISOWeek.ToDateTime(godina, sedmica, DayOfWeek.Thursday).Month;
        var obicni = await db.Products
            .Where(p => p.Vrsta == VrstaProizvoda.Obican && p.IsAvailable)
            .Select(p => new { p.Name, p.Stock, p.MozeUKorpicu, p.Mjeseci, p.NabavnaCijena })
            .ToListAsync(ct);
        var bezZalihe = obicni
            .Where(p => p.Stock <= 0 && (p.Mjeseci.Length == 0 || p.Mjeseci.Contains(mjesec)))
            .Select(p => p.Name).OrderBy(n => n).ToList();
        if (bezZalihe.Count > 0)
            zadaci.Add(new ZadatakDto
            {
                Kljuc = "bez_zalihe", Nivo = "upozorenje", Broj = bezZalihe.Count,
                Naslov = Mnozina(bezZalihe.Count, "artikal u sezoni nema", "artikla u sezoni nemaju", "artikala u sezoni nema") + " zalihu",
                Opis = string.Join(", ", bezZalihe.Take(5)) + (bezZalihe.Count > 5 ? " …" : "") + " — ne mogu se kupiti ni ući u korpicu.",
                Link = "/admin/products?filter=bez-zalihe", Akcija = "Dopuni zalihu",
            });

        var bezNabavne = obicni.Count(p => p.MozeUKorpicu && p.NabavnaCijena is null or <= 0);
        if (bezNabavne > 0)
            zadaci.Add(new ZadatakDto
            {
                Kljuc = "bez_nabavne", Nivo = "upozorenje", Broj = bezNabavne,
                Naslov = Mnozina(bezNabavne, "artikal za korpice nema", "artikla za korpice nemaju", "artikala za korpice nema") + " nabavnu cijenu",
                Opis = "Generator im ne može provjeriti maržu.",
                Link = "/admin/products?filter=bez-nabavne", Akcija = "Unesi nabavne",
            });

        var prijave = await db.PartnerPrijave.CountAsync(p => p.Status == StatusPrijave.Nova, ct);
        if (prijave > 0)
            zadaci.Add(new ZadatakDto
            {
                Kljuc = "prijave_partnera", Nivo = "info", Broj = prijave,
                Naslov = Mnozina(prijave, "nova prijava", "nove prijave", "novih prijava") + " domaćina",
                Opis = "Javi se domaćinu i označi prijavu kao obrađenu.",
                Link = "/admin/partneri", Akcija = "Pogledaj",
            });

        return new AdminZadaciDto
        {
            Godina = godina,
            Sedmica = sedmica,
            Zadaci = zadaci,
            Meni = new Dictionary<string, int>
            {
                ["nabavka"] = zadaci.FirstOrDefault(z => z.Kljuc == "nabavka")?.Broj ?? 0,
                ["korpice"] = neobjavljeno,
                ["proizvodi"] = bezZalihe.Count,
                ["partneri"] = prijave,
            },
        };
    }

    /// <summary>„1 narudžba čeka", „3 narudžbe čekaju", „5 narudžbi čeka" (11–14 kao 5).</summary>
    private static string Mnozina(int n, string jedan, string dvaDoCetiri, string pet)
    {
        var oblik = (n % 10, n % 100) switch
        {
            (1, not 11) => jedan,
            (>= 2 and <= 4, < 12 or > 14) => dvaDoCetiri,
            _ => pet,
        };
        return $"{n} {oblik}";
    }
}
