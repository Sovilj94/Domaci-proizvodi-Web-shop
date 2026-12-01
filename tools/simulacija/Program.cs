// Simulacija poslovanja za LOKALNU bazu: briše istoriju (narudžbe, pretplate, sadržaje korpica, rute,
// vožnje, troškove, ocjene, mejlove, prijave) i upisuje 52 zaključene sedmice + otvorenu sedmicu.
// Katalog, kupci sa adresama, zone, termini, vozači, podešavanja i sadržaj sajta ostaju.
// Nije dio aplikacije i ne ide na produkciju — samo za razvoj i demo (vidi README.md).
//
//   dotnet run --project tools/simulacija -- --da ["Host=…;Database=…"]
using EPiljara.Application.Features.Admin;
using EPiljara.Application.Features.Korpice;
using EPiljara.Application.Features.Pretplate;
using EPiljara.Domain.Entities;
using EPiljara.Domain.Enums;
using EPiljara.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Unit = EPiljara.Domain.Enums.Unit;

var cs = args.FirstOrDefault(a => a.StartsWith("Host=", StringComparison.OrdinalIgnoreCase))
         ?? "Host=localhost;Port=5432;Database=epiljara;Username=epiljara;Password=epiljara_dev_lozinka";
if (!args.Contains("--da"))
{
    Console.WriteLine("Briše istoriju poslovanja i upisuje simulaciju 12 mjeseci. Pokreni sa --da.");
    return 1;
}
if (!cs.Contains("localhost") && !cs.Contains("127.0.0.1"))
{
    Console.WriteLine("Odbijeno: simulacija radi samo nad lokalnom bazom.");
    return 1;
}

var opts = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(cs).Options;
AppDbContext Novi() => new(opts);
var rnd = new Random(2611);
var sada = DateTime.UtcNow;

/* ---------- 1. brisanje ---------- */

await using (var db = Novi())
{
    await db.Database.ExecuteSqlRawAsync("""
        -- DELETE, ne TRUNCATE: Utisci (sadržaj sajta) pokazuju na ocjene sa ON DELETE SET NULL.
        DELETE FROM "RouteStops";
        DELETE FROM "DeliveryRoutes";
        DELETE FROM "DnevneVoznje";
        DELETE FROM "FiskalniRacuni";
        DELETE FROM "OcjeneIsporuke";
        DELETE FROM "OtkupniListStavke";
        DELETE FROM "OtkupniListovi";
        DELETE FROM "PoeniStavke";
        DELETE FROM "StavkeKorpiceNarudzbe";
        DELETE FROM "OrderItems";
        DELETE FROM "Orders";
        DELETE FROM "Pretplate";
        DELETE FROM "IzbjegnutiArtikli";
        DELETE FROM "ZamjeneSadrzaja";
        DELETE FROM "StavkeSadrzaja";
        DELETE FROM "SedmicniSadrzaji";
        DELETE FROM "Troskovi";
        DELETE FROM "PonavljajuciTroskovi";
        DELETE FROM "EmailPoruke";
        DELETE FROM "EmailKampanje";
        DELETE FROM "PrijaveNovosti";
        DELETE FROM "PrijaveSezone";
        DELETE FROM "PartnerPrijave";
        DELETE FROM "GuestOrderRequestItems";
        DELETE FROM "GuestOrderRequests";
        UPDATE "Users" SET "PreporucioId" = NULL;
        """);
    Console.WriteLine("Istorija obrisana.");
}

/* ---------- 2. referentni podaci ---------- */

KorpiceOpcije ko;
PretplateOpcije po;
List<DeliverySlot> termini;
List<Driver> vozaci;
List<Product> korpice, spajz;
List<CijenaGoriva> gorivo;
List<VrstaTroska> vrste;
List<Kupac> kupci;
(DayOfWeek Dan, string Od, int Cutoff) rok;

await using (var db = Novi())
{
    var pod = await db.Podesavanja.AsNoTracking().SingleAsync();
    ko = PodesavanjaMapa.Korpice(pod);
    po = PodesavanjaMapa.Pretplate(pod);
    rok = await SedmicaHelper.UcitajRokAsync(db, ko, default);
    termini = await db.DeliverySlots.AsNoTracking().OrderBy(s => s.DayOfWeek).ToListAsync();
    vozaci = (await db.Drivers.AsNoTracking().Where(d => d.Aktivan).ToListAsync())
        .OrderByDescending(d => d.UserId != null).ThenBy(d => d.Name).ToList();
    korpice = await db.Products.AsNoTracking()
        .Where(p => p.Vrsta == VrstaProizvoda.Korpica && p.IsAvailable).ToListAsync();
    spajz = await db.Products.AsNoTracking()
        .Where(p => p.Vrsta == VrstaProizvoda.Obican && p.USpajzu && p.IsAvailable).ToListAsync();
    gorivo = await db.CijeneGoriva.AsNoTracking().OrderBy(c => c.VaziOd).ToListAsync();
    vrste = await db.VrsteTroskova.AsNoTracking().ToListAsync();

    var korisnici = await db.Users.AsNoTracking().Where(u => u.Role == UserRole.Customer).ToListAsync();
    var adrese = await db.Addresses.AsNoTracking().Where(a => a.DeliveryZoneId != null).ToListAsync();
    kupci = korisnici
        .Select(u => (u, a: adrese.Where(a => a.UserId == u.Id).OrderByDescending(a => a.IsDefault).FirstOrDefault()))
        .Where(x => x.a is not null)
        .Select(x => new Kupac(x.u, x.a!))
        .OrderBy(_ => rnd.Next())
        .ToList();
    var dostava = await db.DeliveryZones.AsNoTracking().ToDictionaryAsync(z => z.Id, z => z.DeliveryFee);
    foreach (var k in kupci) k.ZonaFee = dostava.GetValueOrDefault(k.Zona);
}
if (termini.Count == 0 || vozaci.Count == 0 || korpice.Count == 0 || kupci.Count == 0)
{
    Console.WriteLine("Nema termina, vozača, korpica ili kupaca sa adresom — nema od čega simulirati.");
    return 1;
}

// Zone se dijele po danima dostave tako da dani budu podjednako puni.
var danZone = new Dictionary<Guid, DeliverySlot>();
{
    var opterecenje = termini.ToDictionary(t => t.Id, _ => 0);
    foreach (var g in kupci.GroupBy(k => k.Zona).OrderByDescending(g => g.Count()))
    {
        var t = termini.MinBy(t => opterecenje[t.Id])!;
        danZone[g.Key] = t;
        opterecenje[t.Id] += g.Count();
    }
}

var otvorena = SedmicaHelper.SedmicaZaNarudzbu(rok.Dan, rok.Od, rok.Cutoff, sada);
var sedmice = Enumerable.Range(-52, 53).Select(i => SedmicaHelper.Pomjeri(otvorena.Godina, otvorena.Sedmica, i)).ToList();
DateTime Rok((int Godina, int Sedmica) w) => SedmicaHelper.DatumIsporuke(w.Godina, w.Sedmica, rok.Dan, rok.Od).AddHours(-rok.Cutoff);
int Mjesec((int Godina, int Sedmica) w) => SezonaVoca.MjesecIsporuke(w.Godina, w.Sedmica, rok.Dan, rok.Od);

// Kupci dolaze postepeno: 20 na početku, ostali ravnomjerno kroz godinu.
for (var i = 0; i < kupci.Count; i++)
{
    var k = kupci[i];
    k.Dolazak = i < 20 ? 0 : Math.Clamp((int)Math.Round(52.0 * (i - 20) / Math.Max(1, kupci.Count - 20)) + rnd.Next(-2, 3), 1, 51);
    k.Sklonost = 0.12 + rnd.NextDouble() * 0.33;
    k.Velicina = Izaberi(rnd, (VelicinaKorpice.Mala, 30), (VelicinaKorpice.Srednja, 45), (VelicinaKorpice.Velika, 25));
    k.Termin = danZone[k.Zona];
}

/* ---------- 3. sedmica po sedmica ---------- */

// Narudžbi sedmično po mjesecu isporuke: zimski početak, rast kroz proljeće, vrh u jesen.
var cilj = new Dictionary<int, double>
{
    [12] = 14, [1] = 16, [2] = 18, [3] = 22, [4] = 27, [5] = 33,
    [6] = 40, [7] = 45, [8] = 48, [9] = 52, [10] = 56, [11] = 58,
};
var pretplate = new List<Pret>();
var brojac = 41;
var ukupnoNarudzbi = 0;
var odometar = vozaci.ToDictionary(v => v.Id, _ => 150_000 + rnd.Next(0, 60_000));
var odZadnjegTocenja = vozaci.ToDictionary(v => v.Id, _ => 0.0);

foreach (var w in sedmice)
{
    var jeOtvorena = w == otvorena;
    var mjesec = Mjesec(w);
    var rokW = Rok(w);
    var rokPrije = Rok(SedmicaHelper.Pomjeri(w.Godina, w.Sedmica, -1));

    await using var db = Novi();

    // Sadržaj korpica — generator aplikacije, po sezoni mjeseca i potražnji prethodnih sedmica.
    var generator = new GenerisiSedmicniSadrzajHandler(db, Options.Create(ko));
    foreach (var k in korpice.Where(k => !SezonaVoca.VanSezone(ko, k.TipKorpice, mjesec)))
        await generator.Handle(new GenerisiSedmicniSadrzajCommand(w.Godina, w.Sedmica, k.Id), default);
    var sadrzaji = await db.SedmicniSadrzaji
        .Include(s => s.Stavke).ThenInclude(st => st.Product)
        .Where(s => s.Godina == w.Godina && s.Sedmica == w.Sedmica).ToListAsync();
    foreach (var s in sadrzaji)
    {
        s.ObjavljenU = rokPrije;
        s.Status = jeOtvorena ? StatusSadrzaja.Objavljen : StatusSadrzaja.Zakljucan;
        if (!jeOtvorena) s.ZakljucanU = rokW;
    }
    var sadrzajKorpice = sadrzaji.Where(s => s.Stavke.Count > 0).ToDictionary(s => s.KorpicaId);
    Product? Korpica(TipKorpice tip, VelicinaKorpice v) =>
        korpice.FirstOrDefault(k => k.TipKorpice == tip && k.Velicina == v && sadrzajKorpice.ContainsKey(k.Id));
    var voceUSezoni = !SezonaVoca.VanSezone(ko, TipKorpice.Voce, mjesec);

    var aktivni = kupci.Where(k => k.Dolazak <= sedmice.IndexOf(w) && !k.Otisao).ToList();
    // Decembar na kraju godine nastavlja novembarski nivo; zimski početak važi samo za prvi decembar.
    var nivo = mjesec == 12 && sedmice.IndexOf(w) > 26 ? cilj[11] : cilj[mjesec];
    var ciljSedmice = nivo * (0.9 + rnd.NextDouble() * 0.2) * (jeOtvorena ? 0.55 : 1);
    var narudzbe = new List<Order>();

    Order Nova(Kupac k, DateTime kreirana, Guid? pretplataId, DeliverySlot termin)
    {
        var o = new Order
        {
            Code = $"EP-{kreirana:yyMM}-{brojac++:D4}",
            PublicToken = Guid.NewGuid().ToString("N"),
            CustomerId = k.User.Id, CustomerName = k.User.Name, CustomerEmail = k.User.Email, CustomerPhone = k.User.Phone,
            DeliveryAddress = k.Adresa.FullAddress, Latitude = k.Adresa.Latitude, Longitude = k.Adresa.Longitude,
            DeliveryZoneId = k.Zona, DeliverySlotId = termin.Id,
            Godina = w.Godina, Sedmica = w.Sedmica, CreatedAt = kreirana, PretplataId = pretplataId,
            Status = OrderStatus.Confirmed, ZakljucanaU = jeOtvorena ? null : rokW,
        };
        narudzbe.Add(o);
        return o;
    }

    void DodajKorpicu(Order o, Product korpica, decimal cijena, int komada = 1)
    {
        var red = new OrderItem
        {
            ProductId = korpica.Id, ProductName = korpica.Name, Unit = Unit.Kom, Quantity = komada,
            UnitPrice = cijena, ImageUrl = korpica.ImageUrl,
        };
        foreach (var st in sadrzajKorpice[korpica.Id].Stavke)
            red.KorpicaStavke.Add(new StavkaKorpiceNarudzbe
            {
                ProductId = st.ProductId, ProductName = st.Product?.Name ?? "", Unit = st.Product?.Unit ?? Unit.Kg,
                Kolicina = st.Kolicina, JedinicnaCijena = st.JedinicnaCijena,
            });
        o.Items.Add(red);
    }

    void DodajSpajz(Order o, int koliko)
    {
        foreach (var p in spajz.OrderBy(_ => rnd.Next()).Take(koliko))
        {
            decimal kol = p.Unit switch
            {
                Unit.Kg => rnd.Next(2) == 0 ? 0.5m : 1m,
                Unit.L => rnd.Next(1, 3),
                _ => p.Price < 1m ? 10 * rnd.Next(1, 4) : rnd.Next(1, 3),
            };
            o.Items.Add(new OrderItem
            {
                ProductId = p.Id, ProductName = p.Name, Unit = p.Unit, Quantity = kol, UnitPrice = p.Price, ImageUrl = p.ImageUrl,
            });
        }
    }

    // Nove pretplate (najviše ~38 % sedmičnih narudžbi) i otkazivanja poslije obaveze.
    var udioPretplata = 0.38 * ciljSedmice;
    foreach (var k in aktivni.Where(k => k.Pretplata is null && sedmice.IndexOf(w) - k.Dolazak >= 3).OrderBy(_ => rnd.Next()))
    {
        if (pretplate.Count(p => p.Aktivna && p.Tip == TipKorpice.Povrce) >= udioPretplata || rnd.NextDouble() > 0.05) continue;
        var plan = Izaberi(rnd, (PlanPretplate.Nedjeljna, 40), (PlanPretplate.Mjesecna, 40), (PlanPretplate.TriMjeseca, 20));
        k.Pretplata = NovaPretplata(k, TipKorpice.Povrce, plan, rokPrije.AddHours(rnd.Next(1, 100)));
    }
    if (voceUSezoni && mjesec is >= 5 and <= 7)
        foreach (var k in aktivni.Where(k => k.Pretplata is { Aktivna: true } && k.Voce is null && rnd.NextDouble() < 0.03))
            k.Voce = NovaPretplata(k, TipKorpice.Voce, PlanPretplate.Nedjeljna, rokPrije.AddHours(rnd.Next(1, 100)));

    Pret NovaPretplata(Kupac k, TipKorpice tip, PlanPretplate plan, DateTime kreirana)
    {
        var korpica = korpice.First(x => x.TipKorpice == tip && x.Velicina == k.Velicina);
        var p = new Pret(new Pretplata
        {
            UserId = k.User.Id, ProductId = korpica.Id, DeliveryZoneId = k.Zona, DeliverySlotId = k.Termin.Id,
            DeliveryAddress = k.Adresa.FullAddress, Latitude = k.Adresa.Latitude, Longitude = k.Adresa.Longitude,
            Plan = plan, ObavezaIsporuka = PretplatnaCijena.Obaveza(plan, po), CreatedAt = kreirana,
            Status = StatusPretplate.Aktivna,
        }, k, tip, korpica);
        db.Pretplate.Add(p.E);
        pretplate.Add(p);
        return p;
    }

    // Narudžbe iz pretplata: posao ih pravi prije roka; voće van sezone je na pauzi.
    foreach (var p in pretplate.Where(p => p.Aktivna))
    {
        if (p.Tip == TipKorpice.Voce && !voceUSezoni) continue;
        if (!sadrzajKorpice.ContainsKey(p.Korpica.Id)) continue;
        var kada = rokW.AddHours(-po.SatiUnaprijed).AddMinutes(rnd.Next(0, 90));
        if (kada > sada) continue;   // posao ih pravi tek prije roka — za otvorenu sedmicu to radi API
        var o = Nova(p.Kupac, kada, p.E.Id, p.Kupac.Termin);
        DodajKorpicu(o, p.Korpica, PretplatnaCijena.Izracunaj(p.Korpica.Price, p.E.Plan, po));
        if (rnd.NextDouble() < 0.3) DodajSpajz(o, rnd.Next(1, 3));
        p.Narudzbe.Add(o);
    }

    // Jednokratne narudžbe do cilja sedmice, od aktivnih kupaca po sklonosti.
    var preostalo = (int)Math.Round(ciljSedmice) - narudzbe.Count;
    var izabrani = aktivni.Where(k => narudzbe.All(o => o.CustomerId != k.User.Id))
        .Select(k => (k, tezina: rnd.NextDouble() * k.Sklonost))
        .OrderByDescending(x => x.tezina).Take(Math.Max(0, preostalo)).Select(x => x.k).ToList();
    var prozor = (jeOtvorena ? sada : rokW) - rokPrije;
    foreach (var k in izabrani)
    {
        var kreirana = rokPrije + TimeSpan.FromTicks((long)(prozor.Ticks * Math.Sqrt(rnd.NextDouble())));
        var o = Nova(k, kreirana, null, k.Termin);
        if (rnd.NextDouble() < 0.82)
        {
            var tip = voceUSezoni && rnd.NextDouble() < 0.3 ? TipKorpice.Voce : TipKorpice.Povrce;
            var korpica = Korpica(tip, k.Velicina) ?? Korpica(TipKorpice.Povrce, k.Velicina);
            if (korpica is not null) DodajKorpicu(o, korpica, korpica.Price, rnd.NextDouble() < 0.05 ? 2 : 1);
            if (voceUSezoni && tip == TipKorpice.Povrce && rnd.NextDouble() < 0.18 && Korpica(TipKorpice.Voce, VelicinaKorpice.Mala) is { } v)
                DodajKorpicu(o, v, v.Price);
            if (rnd.NextDouble() < 0.55) DodajSpajz(o, rnd.Next(1, 4));
        }
        else DodajSpajz(o, rnd.Next(2, 5));
        if (o.Items.Count == 0) DodajSpajz(o, 2);
    }

    // Iznosi, statusi, zatvaranje.
    foreach (var o in narudzbe)
    {
        var zona = kupci.First(k => k.User.Id == o.CustomerId).ZonaFee;
        o.Subtotal = o.Items.Sum(i => Math.Round(i.Quantity * i.UnitPrice, 2));
        o.DeliveryFee = zona;
        o.TotalAmount = o.Subtotal + o.DeliveryFee;
        if (jeOtvorena) continue;

        var termin = termini.First(t => t.Id == o.DeliverySlotId);
        var isporuka = SedmicaHelper.DatumIsporuke(w.Godina, w.Sedmica, (DayOfWeek)termin.DayOfWeek, termin.TimeFrom);
        var x = rnd.NextDouble();
        if (o.PretplataId is null && x < 0.03)
        {
            o.Status = OrderStatus.Cancelled;
            o.ZakljucanaU = null;
        }
        else if (isporuka > sada) o.Status = OrderStatus.Confirmed;   // današnja/sutrašnja tura još nije krenula
        else if (x < 0.05)
        {
            o.Status = OrderStatus.FailedDelivery;
            o.RazlogNeuspjeha = Izaberi(rnd, (RazlogNeuspjeleDostave.NijeKodKuce, 60), (RazlogNeuspjeleDostave.NeJavljaSe, 30), (RazlogNeuspjeleDostave.PogresnaAdresa, 10));
            o.ZatvorenaU = isporuka.AddMinutes(rnd.Next(0, 240));
        }
        else
        {
            o.Status = OrderStatus.Delivered;
            o.ZatvorenaU = isporuka.AddMinutes(rnd.Next(0, 240));
            if (rnd.NextDouble() < 0.22 && o.ZatvorenaU.Value.AddDays(1) < sada)
                o.Ocjena = new OcjenaIsporuke
                {
                    Ocjena = Izaberi(rnd, (5, 70), (4, 22), (3, 6), (2, 2)),
                    Kreirana = o.ZatvorenaU.Value.AddHours(rnd.Next(12, 36)),
                };
        }
    }
    db.Orders.AddRange(narudzbe);
    await db.SaveChangesAsync();
    ukupnoNarudzbi += narudzbe.Count;

    // Rute i vožnje po danu dostave: jedan kombi na do 28 stanica.
    if (!jeOtvorena)
        foreach (var termin in termini)
        {
            var dana = narudzbe.Where(o => o.DeliverySlotId == termin.Id && o.Status != OrderStatus.Cancelled).ToList();
            if (dana.Count == 0) continue;
            var isporuka = SedmicaHelper.DatumIsporuke(w.Godina, w.Sedmica, (DayOfWeek)termin.DayOfWeek, termin.TimeFrom);
            var datum = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(isporuka, SedmicaHelper.Zona));
            var zavrsena = isporuka < sada;
            var kombija = Math.Min(vozaci.Count, (int)Math.Ceiling(dana.Count / 28.0));
            var poZonama = dana.OrderBy(o => o.DeliveryZoneId).ThenBy(o => o.Latitude).ToList();
            var velicina = (int)Math.Ceiling(poZonama.Count / (double)kombija);
            for (var i = 0; i < kombija; i++)
            {
                var dio = poZonama.Skip(i * velicina).Take(velicina).ToList();
                if (dio.Count == 0) continue;
                var vozac = vozaci[i];
                var km = 14 + 1.6 * dio.Count + rnd.NextDouble() * 6;
                var ruta = new DeliveryRoute
                {
                    Date = datum, DriverId = vozac.Id, Naziv = $"{vozac.Name} · {datum:dd.MM.}",
                    Status = zavrsena ? RouteStatus.Completed : RouteStatus.Optimized,
                    DuzinaMetara = km * 1000, KilometrazaMetara = km * 1000, TrajanjeSekundi = 2400 + 360 * dio.Count,
                    RedniBroj = 1, IzvorRedoslijeda = "osrm",
                };
                for (var s = 0; s < dio.Count; s++) ruta.Stops.Add(new RouteStop { OrderId = dio[s].Id, Sequence = s + 1 });
                db.DeliveryRoutes.Add(ruta);
                if (!zavrsena) continue;

                var pocetak = odometar[vozac.Id];
                odometar[vozac.Id] += (int)Math.Round(km);
                odZadnjegTocenja[vozac.Id] += km;
                var voznja = new DnevnaVoznja
                {
                    DriverId = vozac.Id, Datum = datum, KmPocetak = pocetak, KmKraj = odometar[vozac.Id],
                    PredanoGotovine = dio.Where(o => o.Status == OrderStatus.Delivered).Sum(o => o.TotalAmount),
                    PredanoU = isporuka.AddHours(4.5),
                };
                if (odZadnjegTocenja[vozac.Id] > 120)
                {
                    var litara = Math.Round((decimal)(odZadnjegTocenja[vozac.Id] * 0.11), 2);
                    var cijena = gorivo.LastOrDefault(c => c.VaziOd <= datum)?.CijenaPoLitru ?? 2.6m;
                    voznja.Litara = litara;
                    voznja.PlacenoGorivo = Math.Round(litara * cijena, 2);
                    voznja.PlacenoUneseno = isporuka.AddHours(5);
                    odZadnjegTocenja[vozac.Id] = 0;
                }
                db.DnevneVoznje.Add(voznja);
            }
        }

    // Kupci koji odlaze (rijetko) i otkazane pretplate poslije obaveze.
    foreach (var k in aktivni.Where(k => k.Pretplata is null && rnd.NextDouble() < 0.008)) k.Otisao = true;
    foreach (var p in pretplate.Where(p => p.Aktivna && p.Narudzbe.Count >= Math.Max(4, p.E.ObavezaIsporuka) && rnd.NextDouble() < 0.012))
    {
        p.E.Status = StatusPretplate.Otkazana;
        p.E.OtkazanaU = rokW.AddHours(rnd.Next(1, 120));
        if (db.Entry(p.E).State == EntityState.Detached) Samo(db, p.E);
    }
    await db.SaveChangesAsync();
    Console.WriteLine($"{w.Godina}-W{w.Sedmica:00}: {narudzbe.Count} narudžbi, pretplata aktivnih {pretplate.Count(p => p.Aktivna)}");
}

/* ---------- 4. završno: pretplate, kupci, troškovi ---------- */

await using (var db = Novi())
{
    foreach (var p in pretplate)
    {
        var isporucene = p.Narudzbe.Where(o => o.Status == OrderStatus.Delivered).ToList();
        p.E.BrojIsporuka = isporucene.Count;
        if (p.Narudzbe.LastOrDefault() is { } zadnja) (p.E.PoslednjaGodina, p.E.PoslednjaSedmica) = (zadnja.Godina, zadnja.Sedmica);
        if (p.Tip == TipKorpice.Voce && p.Aktivna)
            p.E.ObavijestSezoneGodina = SezonaVoca.GodinaPovratka(ko, SedmicaHelper.DatumIsporuke(otvorena.Godina, otvorena.Sedmica, rok.Dan, rok.Od));
        Samo(db, p.E);
    }

    var korisnici = await db.Users.Where(u => u.Role == UserRole.Customer).ToDictionaryAsync(u => u.Id);
    var ranijiKupci = new List<Guid>();
    foreach (var k in kupci.OrderBy(k => k.Dolazak))
    {
        var u = korisnici[k.User.Id];
        var dolazak = Rok(sedmice[k.Dolazak]).AddDays(-rnd.Next(1, 7));
        u.CreatedAt = dolazak;
        if (ranijiKupci.Count > 5 && rnd.NextDouble() < 0.12) u.PreporucioId = ranijiKupci[rnd.Next(ranijiKupci.Count)];
        ranijiKupci.Add(u.Id);
    }

    Guid Vrsta(string naziv) => vrste.First(v => v.Naziv == naziv).Id;
    var prviMjesec = Rok(sedmice[0]);
    var (pg, pm) = (prviMjesec.Year, prviMjesec.Month);
    void Ponavljajuci(string vrsta, decimal iznos, string opis, int odG, int odM, int? doG = null, int? doM = null) =>
        db.PonavljajuciTroskovi.Add(new PonavljajuciTrosak
        {
            VrstaTroskaId = Vrsta(vrsta), Iznos = iznos, Opis = opis, OdGodina = odG, OdMjesec = odM, DoGodina = doG, DoMjesec = doM,
        });
    Ponavljajuci("Zakup magacina", 300m, "Magacin u Stričićima", pg, pm);
    Ponavljajuci("Struja i voda", 95m, "Hladnjača i magacin", pg, pm);
    Ponavljajuci("Telefon i internet", 45m, "Paket za firmu", pg, pm);
    Ponavljajuci("Knjigovodstvo", 100m, "Knjigovodstvena agencija", pg, pm);
    Ponavljajuci("Plate", 600m, "Pomoć u pakovanju (pola radnog vremena)", 2026, 5);

    void Jednokratni(int g, int m, int d, string vrsta, decimal iznos, string opis) =>
        db.Troskovi.Add(new Trosak { Datum = new DateOnly(g, m, d), VrstaTroskaId = Vrsta(vrsta), Iznos = iznos, Opis = opis });
    for (var i = 0; i < 12; i++)
    {
        var m = new DateTime(pg, pm, 1).AddMonths(i);
        if (new DateTime(m.Year, m.Month, 1) > sada) break;
        Jednokratni(m.Year, m.Month, 5, "Gajbe i povratna ambalaža", 60m + 10m * i + rnd.Next(0, 40), "Gajbe, kese i etikete");
        if (i % 3 == 1) Jednokratni(m.Year, m.Month, 14, "Održavanje vozila", 120m + rnd.Next(0, 280), "Servis kombija");
        if (m.Month is 3 or 5 or 9) Jednokratni(m.Year, m.Month, 10, "Marketing", 150m + rnd.Next(0, 150), "Oglasi na društvenim mrežama");
        if (m.Month == 3) Jednokratni(m.Year, m.Month, 20, "Osiguranje i registracija", 680m, "Registracija kombija");
        if (i == 0) Jednokratni(m.Year, m.Month, 8, "Oprema", 350m, "Vaga i police");
        if (m.Month == 6) Jednokratni(m.Year, m.Month, 12, "Oprema", 900m, "Rashladna vitrina");
        if (rnd.NextDouble() < 0.4) Jednokratni(m.Year, m.Month, 25, "Ostalo", 20m + rnd.Next(0, 60), "Sitni troškovi");
    }
    await db.SaveChangesAsync();
}

Console.WriteLine($"Gotovo: {ukupnoNarudzbi} narudžbi, {pretplate.Count} pretplata, {kupci.Count} kupaca.");
return 0;

static T Izaberi<T>(Random rnd, params (T Vrijednost, int Tezina)[] izbor)
{
    var r = rnd.Next(izbor.Sum(x => x.Tezina));
    foreach (var (v, t) in izbor)
    {
        if (r < t) return v;
        r -= t;
    }
    return izbor[^1].Vrijednost;
}

// Pretplata iz ranije sedmice nosi navigacije na korpicu/zonu iz tog konteksta; Update bi vukao cijeli
// graf (i sudario se sa istom korpicom iz druge sedmice) — označava se samo njen red.
static void Samo(AppDbContext db, Pretplata p)
{
    (p.User, p.Product, p.DeliveryZone, p.DeliverySlot) = (null, null, null, null);
    db.Entry(p).State = EntityState.Modified;
}

sealed class Kupac(User user, Address adresa)
{
    public User User { get; } = user;
    public Address Adresa { get; } = adresa;
    public Guid Zona => Adresa.DeliveryZoneId!.Value;
    public decimal ZonaFee { get; set; }
    public int Dolazak { get; set; }
    public double Sklonost { get; set; }
    public VelicinaKorpice Velicina { get; set; }
    public DeliverySlot Termin { get; set; } = null!;
    public bool Otisao { get; set; }
    public Pret? Pretplata { get; set; }
    public Pret? Voce { get; set; }
}

sealed class Pret(Pretplata e, Kupac kupac, TipKorpice tip, Product korpica)
{
    public Pretplata E { get; } = e;
    public Kupac Kupac { get; } = kupac;
    public TipKorpice Tip { get; } = tip;
    public Product Korpica { get; } = korpica;
    public List<Order> Narudzbe { get; } = [];
    public bool Aktivna => E.Status == StatusPretplate.Aktivna;
}
