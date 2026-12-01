using EPiljara.Application.Common.Interfaces;
using EPiljara.Domain.Common;
using EPiljara.Domain.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace EPiljara.Application.Features.Slike;

/// <summary>
/// Veza proizvoda sa njegovim slikama (fotografija i izrez) i istorija slika.
///
/// <list type="bullet">
/// <item>Trenutne slike proizvoda nose <see cref="Slika.ProductId"/> i <c>ArhiviranaAt = null</c>.</item>
/// <item>Zamijenjena ili uklonjena slika se <b>arhivira</b> — ostaje u istoriji proizvoda (može se
/// vratiti iz forme) i dalje se servira, jer je stare narudžbe pamte po URL-u.</item>
/// <item>Brisanje proizvoda briše njegove slike, osim onih koje istorija još treba: URL zapamćen u
/// stavci narudžbe/zahtjeva, ili trenutne slike proizvoda koji je bio u narudžbama i korpicama
/// (ti ekrani čitaju sliku sa proizvoda). One ostaju arhivirane.</item>
/// <item>Slika koju koristi i nešto drugo (kategorija, domaćin, recept, blok, drugi proizvod) se
/// nikad ne briše.</item>
/// </list>
/// </summary>
public static class SlikeProizvoda
{
    /// <summary>Ključ slike iz URL-a polja (<c>/slike/products/x.jpg</c> → <c>products/x.jpg</c>); null za ostalo.</summary>
    public static string? Kljuc(string? url) =>
        url is not null && url.StartsWith(SlikePravila.Prefiks, StringComparison.Ordinal) && url.Length > SlikePravila.Prefiks.Length
            ? url[SlikePravila.Prefiks.Length..]
            : null;

    /// <summary>
    /// Poziva se nakon što su <c>ImageUrl</c>/<c>IzrezUrl</c> postavljeni: trenutne slike se vežu za
    /// proizvod (i izlaze iz arhive ako su vraćene iz istorije), a prethodne koje više nisu u
    /// upotrebi idu u istoriju. Ne snima — to radi pozivalac.
    /// </summary>
    public static async Task UskladiAsync(IAppDbContext db, Product p, IEnumerable<string?> prethodniUrlovi,
        DateTime sada, CancellationToken ct)
    {
        var trenutni = TrenutniKljucevi(p);
        var prethodni = prethodniUrlovi.Select(Kljuc).OfType<string>().Except(trenutni).ToHashSet();
        var svi = trenutni.Concat(prethodni).ToList();
        if (svi.Count == 0) return;

        var slike = await db.Slike.Where(s => svi.Contains(s.Kljuc)).ToListAsync(ct);
        foreach (var s in slike)
        {
            if (trenutni.Contains(s.Kljuc))
            {
                s.ProductId = p.Id;
                s.ArhiviranaAt = null;
            }
            // Tuđa slika (drugi proizvod) ostaje kakva jeste.
            else if (s.ProductId is null || s.ProductId == p.Id)
            {
                s.ProductId = p.Id;
                s.ArhiviranaAt ??= sada;
            }
        }
    }

    /// <summary>Slike obrisanog proizvoda: briše ono što istoriji ne treba, ostalo arhivira. Ne snima.</summary>
    public static async Task PocistiZaObrisaniAsync(IAppDbContext db, Product p, DateTime sada, CancellationToken ct)
    {
        var trenutni = TrenutniKljucevi(p);
        var slike = await db.Slike
            .Where(s => s.ProductId == p.Id || trenutni.Contains(s.Kljuc))
            .ToListAsync(ct);
        // Slika koju je u međuvremenu preuzeo drugi proizvod nije više ova.
        slike.RemoveAll(s => s.ProductId is not null && s.ProductId != p.Id);
        if (slike.Count == 0) return;

        var urlovi = slike.Select(s => SlikePravila.Url(s.Kljuc)).ToList();
        var potrebni = await KoristeSeVanProizvodaAsync(db, p.Id, urlovi, ct);
        var imaIstoriju = await ImaIstorijuAsync(db, p.Id, ct);

        foreach (var s in slike)
        {
            var url = SlikePravila.Url(s.Kljuc);
            if (potrebni.Contains(url) || (imaIstoriju && trenutni.Contains(s.Kljuc)))
            {
                s.ProductId = p.Id;
                s.ArhiviranaAt ??= sada;
            }
            else
            {
                db.Slike.Remove(s);
            }
        }
    }

    /// <summary>
    /// Trajno briše jednu sliku iz istorije proizvoda — samo arhiviranu i samo ako je ništa
    /// drugo ne koristi. Ne snima.
    /// </summary>
    public static async Task ObrisiIzIstorijeAsync(IAppDbContext db, Guid productId, string kljuc, CancellationToken ct)
    {
        var slika = await db.Slike.FirstOrDefaultAsync(s => s.Kljuc == kljuc && s.ProductId == productId, ct)
            ?? throw new NotFoundException("Slika nije u istoriji ovog proizvoda.");
        if (slika.ArhiviranaAt is null)
            throw new DomainException("Slika je trenutna slika proizvoda — prvo je zamijeni ili ukloni.", "slika_u_upotrebi");

        var url = SlikePravila.Url(kljuc);
        if ((await KoristeSeVanProizvodaAsync(db, productId, [url], ct)).Count > 0)
            throw new DomainException("Slika se još prikazuje u starim narudžbama ili na drugom mjestu, pa ostaje.",
                "slika_u_upotrebi");
        db.Slike.Remove(slika);
    }

    private static HashSet<string> TrenutniKljucevi(Product p) =>
        new[] { p.ImageUrl, p.IzrezUrl }.Select(Kljuc).OfType<string>().ToHashSet();

    /// <summary>URL-ovi koje drži nešto osim samog proizvoda: zapamćene stavke narudžbi i drugi dijelovi sajta.</summary>
    private static async Task<HashSet<string>> KoristeSeVanProizvodaAsync(IAppDbContext db, Guid productId,
        IReadOnlyCollection<string> urlovi, CancellationToken ct)
    {
        var u = urlovi.ToList();
        var nadjeni = new List<string?>();
        nadjeni.AddRange(await db.OrderItems.IgnoreQueryFilters().Where(x => u.Contains(x.ImageUrl!)).Select(x => x.ImageUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.GuestOrderRequestItems.IgnoreQueryFilters().Where(x => u.Contains(x.ImageUrl!)).Select(x => x.ImageUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.Products.IgnoreQueryFilters().Where(x => x.Id != productId && u.Contains(x.ImageUrl!)).Select(x => x.ImageUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.Products.IgnoreQueryFilters().Where(x => x.Id != productId && u.Contains(x.IzrezUrl!)).Select(x => x.IzrezUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.Categories.IgnoreQueryFilters().Where(x => u.Contains(x.ImageUrl!)).Select(x => x.ImageUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.Producers.IgnoreQueryFilters().Where(x => u.Contains(x.PhotoUrl!)).Select(x => x.PhotoUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.Recepti.IgnoreQueryFilters().Where(x => u.Contains(x.SlikaUrl!)).Select(x => x.SlikaUrl).ToListAsync(ct));
        nadjeni.AddRange(await db.BlokoviSadrzaja.IgnoreQueryFilters().Where(x => u.Contains(x.SlikaUrl!)).Select(x => x.SlikaUrl).ToListAsync(ct));
        return nadjeni.OfType<string>().ToHashSet();
    }

    /// <summary>Je li proizvod igdje u istoriji koja prikazuje njegovu sliku (narudžbe, zahtjevi, sadržaji korpica).</summary>
    private static async Task<bool> ImaIstorijuAsync(IAppDbContext db, Guid id, CancellationToken ct) =>
        await db.OrderItems.IgnoreQueryFilters().AnyAsync(x => x.ProductId == id, ct)
        || await db.GuestOrderRequestItems.IgnoreQueryFilters().AnyAsync(x => x.ProductId == id, ct)
        || await db.StavkeSadrzaja.IgnoreQueryFilters().AnyAsync(x => x.ProductId == id, ct)
        || await db.ZamjeneSadrzaja.IgnoreQueryFilters().AnyAsync(x => x.ProductId == id, ct)
        || await db.StavkeKorpiceNarudzbe.IgnoreQueryFilters().AnyAsync(x => x.ProductId == id, ct);
}

/* ---------- Admin: istorija slika proizvoda ---------- */

/// <param name="Vrsta">„slika" (fotografija) ili „izrez" — po folderu ključa.</param>
public record SlikaIstorijeDto(string Url, string Kljuc, string Vrsta, DateTime Kreirana, DateTime ArhiviranaAt);

public record GetIstorijaSlikaQuery(Guid ProductId) : IRequest<IReadOnlyList<SlikaIstorijeDto>>;

public class GetIstorijaSlikaHandler(IAppDbContext db) : IRequestHandler<GetIstorijaSlikaQuery, IReadOnlyList<SlikaIstorijeDto>>
{
    public async Task<IReadOnlyList<SlikaIstorijeDto>> Handle(GetIstorijaSlikaQuery q, CancellationToken ct)
    {
        var slike = await db.Slike.AsNoTracking()
            .Where(s => s.ProductId == q.ProductId && s.ArhiviranaAt != null)
            .OrderByDescending(s => s.ArhiviranaAt)
            .Select(s => new { s.Kljuc, s.Kreirana, ArhiviranaAt = s.ArhiviranaAt!.Value })
            .ToListAsync(ct);
        return slike.Select(s => new SlikaIstorijeDto(
            SlikePravila.Url(s.Kljuc), s.Kljuc, s.Kljuc.StartsWith("izrezi/") ? "izrez" : "slika",
            s.Kreirana, s.ArhiviranaAt)).ToList();
    }
}

public record ObrisiSlikuIzIstorijeCommand(Guid ProductId, string Kljuc) : IRequest<Unit>;

public class ObrisiSlikuIzIstorijeHandler(IAppDbContext db) : IRequestHandler<ObrisiSlikuIzIstorijeCommand, Unit>
{
    public async Task<Unit> Handle(ObrisiSlikuIzIstorijeCommand c, CancellationToken ct)
    {
        await SlikeProizvoda.ObrisiIzIstorijeAsync(db, c.ProductId, (c.Kljuc ?? "").Trim().TrimStart('/'), ct);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
