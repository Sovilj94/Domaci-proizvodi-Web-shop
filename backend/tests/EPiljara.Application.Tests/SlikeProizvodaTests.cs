using EPiljara.Application.Features.Admin;
using EPiljara.Application.Features.Slike;
using EPiljara.Domain.Common;
using EPiljara.Domain.Entities;
using EPiljara.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Unit = EPiljara.Domain.Enums.Unit;

namespace EPiljara.Application.Tests;

/// <summary>Slike vezane za proizvod: istorija pri zamjeni, brisanje sa proizvodom, čuvanje za stare narudžbe.</summary>
public class SlikeProizvodaTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private sealed record Okruzenje(Guid CategoryId, Guid ProducerId);

    private static Okruzenje Postavi(TestDb t, params string[] kljucevi)
    {
        var kat = new Category { Name = "Povrće", Slug = "povrce" };
        var proiz = new Producer { Name = "Milan Petrović", Village = "Stričići" };
        t.Db.Categories.Add(kat);
        t.Db.Producers.Add(proiz);
        foreach (var k in kljucevi)
            t.Db.Slike.Add(new Slika { Kljuc = k, ContentType = "image/png", Podaci = Png, Velicina = Png.Length });
        t.Db.SaveChanges();
        return new Okruzenje(kat.Id, proiz.Id);
    }

    private static ProductInput Ulaz(Okruzenje o, string? slika, string? izrez = null) =>
        new("Mrkva", 3m, "kg", 10m, o.CategoryId, o.ProducerId, "", slika, true, false, IzrezUrl: izrez);

    private static async Task<Guid> Napravi(TestDb t, ProductInput ulaz) =>
        (await new CreateProductHandler(t.Db).Handle(new CreateProductCommand(ulaz), default)).Id;

    private static Task Izmijeni(TestDb t, Guid id, ProductInput ulaz) =>
        new UpdateProductHandler(t.Db).Handle(new UpdateProductCommand(id, ulaz), default);

    private static Task Obrisi(TestDb t, Guid id) =>
        new DeleteProductHandler(t.Db).Handle(new DeleteProductCommand(id), default);

    private static Task<IReadOnlyList<SlikaIstorijeDto>> Istorija(TestDb t, Guid id) =>
        new GetIstorijaSlikaHandler(t.Db).Handle(new GetIstorijaSlikaQuery(id), default);

    private static Task<Slika?> Slika(TestDb t, string kljuc) =>
        t.Db.Slike.AsNoTracking().FirstOrDefaultAsync(s => s.Kljuc == kljuc);

    [Fact]
    public async Task Nova_slika_se_veze_za_proizvod_a_zamijenjena_ide_u_istoriju()
    {
        using var t = new TestDb();
        var o = Postavi(t, "products/mrkva-1.jpg", "products/mrkva-2.jpg", "izrezi/mrkva.png");
        var id = await Napravi(t, Ulaz(o, "/slike/products/mrkva-1.jpg", "/slike/izrezi/mrkva.png"));

        (await Slika(t, "products/mrkva-1.jpg"))!.ProductId.Should().Be(id);
        (await Istorija(t, id)).Should().BeEmpty();

        await Izmijeni(t, id, Ulaz(o, "/slike/products/mrkva-2.jpg", "/slike/izrezi/mrkva.png"));

        var istorija = await Istorija(t, id);
        istorija.Should().ContainSingle().Which.Should().Match<SlikaIstorijeDto>(s =>
            s.Url == "/slike/products/mrkva-1.jpg" && s.Vrsta == "slika");
        (await Slika(t, "products/mrkva-2.jpg"))!.ArhiviranaAt.Should().BeNull();
    }

    [Fact]
    public async Task Prazno_polje_uklanja_sliku_null_je_ne_dira_a_vracanje_iz_istorije_je_odarhivira()
    {
        using var t = new TestDb();
        var o = Postavi(t, "products/mrkva-1.jpg", "izrezi/mrkva.png");
        var id = await Napravi(t, Ulaz(o, "/slike/products/mrkva-1.jpg", "/slike/izrezi/mrkva.png"));

        // Stari klijent (null) — ništa se ne mijenja.
        await Izmijeni(t, id, Ulaz(o, null, null));
        (await t.Db.Products.AsNoTracking().SingleAsync(p => p.Id == id)).IzrezUrl.Should().Be("/slike/izrezi/mrkva.png");

        // Prazan string — izrez se uklanja i ide u istoriju.
        await Izmijeni(t, id, Ulaz(o, "/slike/products/mrkva-1.jpg", ""));
        (await t.Db.Products.AsNoTracking().SingleAsync(p => p.Id == id)).IzrezUrl.Should().BeNull();
        (await Istorija(t, id)).Should().ContainSingle(s => s.Vrsta == "izrez");

        // Vraćen iz istorije — ponovo trenutni.
        await Izmijeni(t, id, Ulaz(o, "/slike/products/mrkva-1.jpg", "/slike/izrezi/mrkva.png"));
        (await Istorija(t, id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Brisanje_proizvoda_bez_narudzbi_brise_i_sve_njegove_slike()
    {
        using var t = new TestDb();
        var o = Postavi(t, "products/mrkva-1.jpg", "products/mrkva-2.jpg", "izrezi/mrkva.png");
        var id = await Napravi(t, Ulaz(o, "/slike/products/mrkva-1.jpg", "/slike/izrezi/mrkva.png"));
        await Izmijeni(t, id, Ulaz(o, "/slike/products/mrkva-2.jpg", "/slike/izrezi/mrkva.png"));

        await Obrisi(t, id);

        (await t.Db.Slike.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Brisanje_cuva_slike_koje_stare_narudzbe_prikazuju_i_one_koje_koristi_nesto_drugo()
    {
        using var t = new TestDb();
        var o = Postavi(t, "products/mrkva-1.jpg", "products/mrkva-2.jpg", "products/zajednicka.jpg", "izrezi/mrkva.png");
        var id = await Napravi(t, Ulaz(o, "/slike/products/mrkva-1.jpg", "/slike/izrezi/mrkva.png"));
        // Stara narudžba je zapamtila prvu fotografiju.
        var zona = new DeliveryZone { Name = "Centar", MinOrderAmount = 0m, DeliveryFee = 3m, IsActive = true };
        var slot = new DeliverySlot { DayOfWeek = (int)DayOfWeek.Thursday, TimeFrom = "16:00", TimeTo = "20:00", CutoffHours = 48 };
        t.Db.DeliveryZones.Add(zona);
        t.Db.DeliverySlots.Add(slot);
        var narudzba = new Order
        {
            Code = "EP-1", PublicToken = Guid.NewGuid().ToString("N"),
            CustomerName = "Marko", CustomerPhone = "065", DeliveryAddress = "Ulica 1",
            DeliverySlotId = slot.Id, DeliveryZoneId = zona.Id, Status = OrderStatus.Delivered,
        };
        narudzba.Items.Add(new OrderItem
        {
            ProductId = id, ProductName = "Mrkva", Unit = Unit.Kg, UnitPrice = 3m, Quantity = 1m,
            ImageUrl = "/slike/products/mrkva-1.jpg",
        });
        t.Db.Orders.Add(narudzba);
        // Kategorija koristi sliku koju je proizvod kasnije preuzeo.
        (await t.Db.Categories.SingleAsync()).ImageUrl = "/slike/products/zajednicka.jpg";
        await t.Db.SaveChangesAsync();

        await Izmijeni(t, id, Ulaz(o, "/slike/products/mrkva-2.jpg", "/slike/izrezi/mrkva.png"));
        await Izmijeni(t, id, Ulaz(o, "/slike/products/zajednicka.jpg", "/slike/izrezi/mrkva.png"));
        await Obrisi(t, id);

        // Fotografija iz narudžbe ostaje; trenutni izrez i fotografija ostaju jer je proizvod
        // bio u narudžbi; međuslika mrkva-2 nikome ne treba i briše se.
        (await Slika(t, "products/mrkva-1.jpg")).Should().NotBeNull();
        (await Slika(t, "products/zajednicka.jpg")).Should().NotBeNull();
        (await Slika(t, "izrezi/mrkva.png"))!.ArhiviranaAt.Should().NotBeNull();
        (await Slika(t, "products/mrkva-2.jpg")).Should().BeNull();
    }

    [Fact]
    public async Task Iz_istorije_se_brise_samo_slika_koju_nista_ne_koristi()
    {
        using var t = new TestDb();
        var o = Postavi(t, "products/mrkva-1.jpg", "products/mrkva-2.jpg");
        var id = await Napravi(t, Ulaz(o, "/slike/products/mrkva-1.jpg"));
        await Izmijeni(t, id, Ulaz(o, "/slike/products/mrkva-2.jpg"));
        var handler = new ObrisiSlikuIzIstorijeHandler(t.Db);

        await FluentActions.Invoking(() => handler.Handle(new ObrisiSlikuIzIstorijeCommand(id, "products/mrkva-2.jpg"), default))
            .Should().ThrowAsync<DomainException>();

        await handler.Handle(new ObrisiSlikuIzIstorijeCommand(id, "products/mrkva-1.jpg"), default);
        (await Slika(t, "products/mrkva-1.jpg")).Should().BeNull();
        (await Istorija(t, id)).Should().BeEmpty();
    }
}
