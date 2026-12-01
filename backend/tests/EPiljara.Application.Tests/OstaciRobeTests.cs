using EPiljara.Application.Features.Korpice;
using EPiljara.Application.Features.Nabavka;
using EPiljara.Domain.Common;
using EPiljara.Domain.Entities;
using EPiljara.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Unit = EPiljara.Domain.Enums.Unit;

namespace EPiljara.Application.Tests;

/// <summary>
/// Ostatak robe poslije dostava: upisuje se za razvezenu sedmicu, pojavljuje se u nabavci
/// sljedeće uz pregled (uredno / otpis) i umanjuje ono što se kupuje — pakuje se i dalje sve.
/// </summary>
public class OstaciRobeTests
{
    private static (int Godina, int Sedmica) Prethodna(Scenario t) => SedmicaHelper.Pomjeri(t.Godina, t.Sedmica, -1);

    private static async Task<OstatakRobe> OstaloAsync(Scenario t, Guid productId, decimal kolicina)
    {
        var (g, s) = Prethodna(t);
        var o = new OstatakRobe { Godina = g, Sedmica = s, ProductId = productId, Naziv = "Krompir", Jedinica = Unit.Kg, Kolicina = kolicina };
        t.Db.OstaciRobe.Add(o);
        await t.Db.SaveChangesAsync();
        t.Db.ChangeTracker.Clear();
        return o;
    }

    private static async Task ZakljucajSveAsync(Scenario t)
    {
        await t.Db.Orders.ExecuteUpdateAsync(s => s.SetProperty(o => o.ZakljucanaU, DateTime.UtcNow));
        t.Db.ChangeTracker.Clear();
    }

    private static Task<int> NapraviListoveAsync(Scenario t) =>
        new NapraviOtkupneListoveHandler(t.Db, Options.Create(t.Opcije))
            .Handle(new NapraviOtkupneListoveCommand(t.Godina, t.Sedmica), default);

    private static Task Pregledaj(Scenario t, Guid id, decimal otpisano) =>
        new PregledajOstatakHandler(t.Db).Handle(new PregledajOstatakCommand(id, new PregledOstatkaInput(otpisano)), default);

    [Fact]
    public async Task Ostatak_prethodne_sedmice_umanjuje_nabavku_a_pakuje_se_sve()
    {
        using var t = await Scenario.NapraviAsync(objaviSadrzaj: true, prijavljen: true);
        await t.PosaljiArtikalAsync(t.KrompirId, 5m);
        await OstaloAsync(t, t.KrompirId, 2m);

        var lista = await t.PakerskaListaAsync();

        var krompir = lista.Stavke.Single(s => s.ProductId == t.KrompirId);
        Assert.Equal(5m, krompir.Kolicina);
        Assert.Equal(2m, krompir.OdOstatka);
        Assert.Equal(3m, krompir.ZaNabavku);
        var ostatak = Assert.Single(lista.Ostaci);
        Assert.Equal(2m, ostatak.UNarudzbama);
        Assert.Null(ostatak.ProvjerenoAt);

        await ZakljucajSveAsync(t);
        await NapraviListoveAsync(t);
        var stavka = await t.Db.OtkupniListStavke.SingleAsync(s => s.ProductId == t.KrompirId);
        Assert.Equal(3m, stavka.Naruceno);
    }

    [Fact]
    public async Task Ostatak_veci_od_narudzbi_pokriva_sve_i_artikal_ne_ide_na_otkupni_list()
    {
        using var t = await Scenario.NapraviAsync(objaviSadrzaj: true, prijavljen: true);
        await t.PosaljiArtikalAsync(t.KrompirId, 5m);
        await OstaloAsync(t, t.KrompirId, 10m);

        var krompir = (await t.PakerskaListaAsync()).Stavke.Single(s => s.ProductId == t.KrompirId);
        Assert.Equal(0m, krompir.ZaNabavku);

        await ZakljucajSveAsync(t);
        await NapraviListoveAsync(t);
        Assert.False(await t.Db.OtkupniListStavke.AnyAsync(s => s.ProductId == t.KrompirId));
    }

    [Fact]
    public async Task Otpis_vraca_kupovinu_i_oznacava_otkupne_listove_zastarjelim()
    {
        using var t = await Scenario.NapraviAsync(objaviSadrzaj: true, prijavljen: true);
        await t.PosaljiArtikalAsync(t.KrompirId, 5m);
        var o = await OstaloAsync(t, t.KrompirId, 2m);
        await ZakljucajSveAsync(t);
        await NapraviListoveAsync(t);

        await Pregledaj(t, o.Id, 1.5m);
        t.Db.ChangeTracker.Clear();

        var lista = await t.PakerskaListaAsync();
        Assert.Equal(4.5m, lista.Stavke.Single(s => s.ProductId == t.KrompirId).ZaNabavku);
        Assert.NotNull(lista.Ostaci.Single().ProvjerenoAt);
        Assert.True(await t.Db.OtkupniListovi.AllAsync(l => l.Zastario));

        await Assert.ThrowsAsync<DomainException>(() => Pregledaj(t, o.Id, 3m));
    }

    [Fact]
    public async Task Unos_predlaze_primljeno_plus_od_ranije_minus_isporuceno_i_cuva_upis()
    {
        using var t = await Scenario.NapraviAsync(objaviSadrzaj: true, prijavljen: true);
        await t.PosaljiArtikalAsync(t.KrompirId, 5m);
        await OstaloAsync(t, t.KrompirId, 1m);
        await ZakljucajSveAsync(t);
        await NapraviListoveAsync(t);
        // Nabavljeno 4 + 1 od ranije, isporučeno 5 → predlog 0; primljeno 5 → predlog 1.
        var stavka = await t.Db.OtkupniListStavke.SingleAsync(s => s.ProductId == t.KrompirId);
        stavka.Primljeno = 5m;
        await t.Db.SaveChangesAsync();
        t.Db.ChangeTracker.Clear();
        var opcije = Options.Create(t.Opcije);

        var unos = await new GetUnosOstatkaHandler(t.Db, opcije).Handle(new GetUnosOstatkaQuery(t.Godina, t.Sedmica), default);

        var red = unos.Stavke.Single(s => s.ProductId == t.KrompirId);
        Assert.Equal(5m, red.Isporuceno);
        Assert.Equal(1m, red.OdRanije);
        Assert.Equal(1m, red.Predlog);
        Assert.Null(red.Ostalo);
        Assert.True(unos.Neisporuceno > 0);

        var sacuvaj = new SacuvajOstatakHandler(t.Db, opcije);
        var posle = await sacuvaj.Handle(new SacuvajOstatakCommand(t.Godina, t.Sedmica,
            new SacuvajOstatakInput([new OstatakStavkaInput(t.KrompirId, 0.8m)])), default);
        Assert.Equal(0.8m, posle.Stavke.Single(s => s.ProductId == t.KrompirId).Ostalo);

        // Pregled pa nova količina — pregled se poništava; null briše upis.
        var upisan = await t.Db.OstaciRobe.SingleAsync(o => o.Sedmica == t.Sedmica);
        await Pregledaj(t, upisan.Id, 0m);
        t.Db.ChangeTracker.Clear();
        await sacuvaj.Handle(new SacuvajOstatakCommand(t.Godina, t.Sedmica,
            new SacuvajOstatakInput([new OstatakStavkaInput(t.KrompirId, 1.2m)])), default);
        t.Db.ChangeTracker.Clear();
        Assert.Null((await t.Db.OstaciRobe.SingleAsync(o => o.Sedmica == t.Sedmica)).ProvjerenoAt);

        await sacuvaj.Handle(new SacuvajOstatakCommand(t.Godina, t.Sedmica,
            new SacuvajOstatakInput([new OstatakStavkaInput(t.KrompirId, null)])), default);
        Assert.False(await t.Db.OstaciRobe.AnyAsync(o => o.Sedmica == t.Sedmica));
    }

    [Fact]
    public void Negativan_ostatak_se_odbija()
    {
        var r = new SacuvajOstatakValidator().Validate(new SacuvajOstatakCommand(2026, 41,
            new SacuvajOstatakInput([new OstatakStavkaInput(Guid.NewGuid(), -1m)])));
        Assert.False(r.IsValid);
    }
}
