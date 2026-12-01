using System.Globalization;
using EPiljara.Application.DTOs;
using EPiljara.Application.Features.Admin.Poslovanje;
using EPiljara.Domain.Enums;
using Microsoft.Extensions.Options;

namespace EPiljara.Application.Tests;

/// <summary>
/// Poslovanje po sedmicama: zadnjih N sedmica čija je isporuka počela, prihod samo od isporučenih.
/// Isporuka četvrtkom 16h (Sarajevo); petak 44/2026 → zadnja je 44, srijeda 44/2026 → zadnja je 43.
/// </summary>
public class PoslovanjeSedmiceTests
{
    private static readonly DateTime Petak44 = ISOWeek.ToDateTime(2026, 44, DayOfWeek.Friday).AddHours(12);

    private static Task<PoslovanjeSedmicaDto> SedmiceAsync(PoslovanjePodaciTest p, DateTime sada, int broj = 12) =>
        new GetPoslovanjeSedmiceHandler(p.T.Db, Options.Create(TestOpcije.Korpice()))
            .Handle(new GetPoslovanjeSedmiceQuery(broj, sada), default);

    /// <summary>
    /// 43: korpica (10, nabavno 2) + 10 jaja (5, nabavno 3) → neto 15, zarada 10, Špajz 5.
    /// 44: 3 kg krompira → neto 6, zarada 3. Otkazana u 43 i isporučena u 45 se ne broje.
    /// </summary>
    [Fact]
    public async Task Dvanaest_sedmica_do_zadnje_isporucene_sa_prihodom_samo_isporucenih()
    {
        using var p = await PoslovanjePodaciTest.NapraviAsync();
        await p.NarudzbaAsync(43, OrderStatus.Delivered, korpica: 1, jaja: 10);
        await p.NarudzbaAsync(43, OrderStatus.Cancelled, krompirKg: 50);
        await p.NarudzbaAsync(44, OrderStatus.Delivered, krompirKg: 3);
        await p.NarudzbaAsync(45, OrderStatus.Delivered, krompirKg: 9);

        var r = await SedmiceAsync(p, Petak44);

        Assert.Equal(12, r.Sedmice.Count);
        Assert.Equal((2026, 33), (r.Sedmice[0].Godina, r.Sedmice[0].Sedmica));
        Assert.Equal((2026, 44), (r.Sedmice[^1].Godina, r.Sedmice[^1].Sedmica));

        var s43 = r.Sedmice[^2];
        Assert.Equal((1, 1, 5m, 15m, 10m, 15m),
            (s43.Narudzbi, s43.Korpica, s43.Spajz, s43.Neto, s43.Zarada, s43.ProsjecnaNarudzba));
        var s44 = r.Sedmice[^1];
        Assert.Equal((1, 0, 6m, 6m, 3m), (s44.Narudzbi, s44.Korpica, s44.Spajz, s44.Neto, s44.Zarada));
        Assert.Equal(DayOfWeek.Thursday, s44.Isporuka.DayOfWeek);
        Assert.All(r.Sedmice.Take(10), s => Assert.Equal((0, 0m), (s.Narudzbi, s.Neto)));
    }

    /// <summary>Sedmica čija isporuka još nije počela nije u nizu — njen prihod bi bio lažna nula.</summary>
    [Fact]
    public async Task Sedmica_prije_isporuke_nije_u_nizu()
    {
        using var p = await PoslovanjePodaciTest.NapraviAsync();
        var srijeda44 = ISOWeek.ToDateTime(2026, 44, DayOfWeek.Wednesday).AddHours(12);

        var r = await SedmiceAsync(p, srijeda44, broj: 4);

        Assert.Equal([40, 41, 42, 43], r.Sedmice.Select(s => s.Sedmica));
    }

    /// <summary>
    /// Sedmica je „u toku" dok ne prođe kraj zadnjeg termina (čet. 16–20h): poređenje pola sedmice sa
    /// cijelom bi pokazalo lažan pad.
    /// </summary>
    [Fact]
    public async Task Sedmica_je_u_toku_do_kraja_zadnjeg_termina()
    {
        using var p = await PoslovanjePodaciTest.NapraviAsync();
        var cetvrtak17h = ISOWeek.ToDateTime(2026, 44, DayOfWeek.Thursday).AddHours(16); // 17h po Sarajevu

        var tokom = await SedmiceAsync(p, cetvrtak17h, broj: 2);
        var poslije = await SedmiceAsync(p, Petak44, broj: 2);

        Assert.Equal([(43, false), (44, true)], tokom.Sedmice.Select(s => (s.Sedmica, s.UToku)));
        Assert.Equal([(43, false), (44, false)], poslije.Sedmice.Select(s => (s.Sedmica, s.UToku)));
    }

    [Fact]
    public async Task Niz_prelazi_granicu_godine()
    {
        using var p = await PoslovanjePodaciTest.NapraviAsync();
        var petak2 = ISOWeek.ToDateTime(2027, 2, DayOfWeek.Friday).AddHours(12);

        var r = await SedmiceAsync(p, petak2, broj: 3);

        Assert.Equal([(2026, 53), (2027, 1), (2027, 2)], r.Sedmice.Select(s => (s.Godina, s.Sedmica)));
    }
}
