using EPiljara.Application.Common.Interfaces;
using EPiljara.Domain.Entities;
using EPiljara.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EPiljara.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : DbContext(options), IAppDbContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Producer> Producers => Set<Producer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<DeliveryZone> DeliveryZones => Set<DeliveryZone>();
    public DbSet<DeliverySlot> DeliverySlots => Set<DeliverySlot>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<DeliveryRoute> DeliveryRoutes => Set<DeliveryRoute>();
    public DbSet<RouteStop> RouteStops => Set<RouteStop>();
    public DbSet<GuestOrderRequest> GuestOrderRequests => Set<GuestOrderRequest>();
    public DbSet<GuestOrderRequestItem> GuestOrderRequestItems => Set<GuestOrderRequestItem>();
    public DbSet<KorpicaKategorija> KorpicaKategorije => Set<KorpicaKategorija>();
    public DbSet<SedmicniSadrzaj> SedmicniSadrzaji => Set<SedmicniSadrzaj>();
    public DbSet<StavkaSadrzaja> StavkeSadrzaja => Set<StavkaSadrzaja>();
    public DbSet<ZamjenaSadrzaja> ZamjeneSadrzaja => Set<ZamjenaSadrzaja>();
    public DbSet<IzbjegnutArtikal> IzbjegnutiArtikli => Set<IzbjegnutArtikal>();
    public DbSet<StavkaKorpiceNarudzbe> StavkeKorpiceNarudzbe => Set<StavkaKorpiceNarudzbe>();
    public DbSet<Pretplata> Pretplate => Set<Pretplata>();
    public DbSet<PoeniStavka> PoeniStavke => Set<PoeniStavka>();
    public DbSet<Utisak> Utisci => Set<Utisak>();
    public DbSet<BlokSadrzaja> BlokoviSadrzaja => Set<BlokSadrzaja>();
    public DbSet<Podesavanja> Podesavanja => Set<Podesavanja>();
    public DbSet<Slika> Slike => Set<Slika>();
    public DbSet<PrijavaNovosti> PrijaveNovosti => Set<PrijavaNovosti>();
    public DbSet<SadrzajSajta> SadrzajSajta => Set<SadrzajSajta>();

    public bool PodrzavaZakljucavanje => Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL";

    /// <summary>Uvijek isti redoslijed (kupac pa kod), da dvije narudžbe ne zaključaju unakrsno.</summary>
    public async Task ZakljucajZaNarudzbuAsync(Guid? kupacId, string? promoKod, CancellationToken ct)
    {
        if (!PodrzavaZakljucavanje) return;
        if (kupacId is { } id)
            await Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Users\" WHERE \"Id\" = {id} FOR UPDATE", ct);
        if (promoKod is not null)
            await Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"PromoKodovi\" WHERE \"Kod\" = {promoKod} FOR UPDATE", ct);
    }
    public DbSet<OcjenaIsporuke> OcjeneIsporuke => Set<OcjenaIsporuke>();
    public DbSet<Recept> Recepti => Set<Recept>();
    public DbSet<ReceptSastojak> ReceptSastojci => Set<ReceptSastojak>();
    public DbSet<Analiza> Analize => Set<Analiza>();
    public DbSet<PartnerPrijava> PartnerPrijave => Set<PartnerPrijava>();
    public DbSet<Magacin> Magacin => Set<Magacin>();
    public DbSet<PromoKod> PromoKodovi => Set<PromoKod>();
    public DbSet<VrstaTroska> VrsteTroskova => Set<VrstaTroska>();
    public DbSet<Trosak> Troskovi => Set<Trosak>();
    public DbSet<PonavljajuciTrosak> PonavljajuciTroskovi => Set<PonavljajuciTrosak>();
    public DbSet<CijenaGoriva> CijeneGoriva => Set<CijenaGoriva>();
    public DbSet<DnevnaVoznja> DnevneVoznje => Set<DnevnaVoznja>();
    public DbSet<EmailPoruka> EmailPoruke => Set<EmailPoruka>();
    public DbSet<EmailKampanja> EmailKampanje => Set<EmailKampanja>();
    public DbSet<FiskalniRacun> FiskalniRacuni => Set<FiskalniRacun>();
    public DbSet<OtkupniList> OtkupniListovi => Set<OtkupniList>();
    public DbSet<OtkupniListStavka> OtkupniListStavke => Set<OtkupniListStavka>();
    public DbSet<OstatakRobe> OstaciRobe => Set<OstatakRobe>();
    public DbSet<PrijavaSezone> PrijaveSezone => Set<PrijavaSezone>();

    /// <summary>
    /// Svaki novi red narudžbe (OrderItem, StavkaKorpiceNarudzbe) bez nabavne cijene dobija
    /// trenutnu nabavnu cijenu artikla (OrderItem i ambalažu). Jedno mjesto umjesto pet putanja koje prave redove —
    /// nova putanja ga ne može zaobići. Postavljena vrijednost se ne dira.
    /// Override bool varijante: SaveChangesAsync(CancellationToken) iz IAppDbContext poziva nju.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await SnimiNabavneCijeneAsync(cancellationToken);
        await SnimiAmbalazuAsync(cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private async Task SnimiNabavneCijeneAsync(CancellationToken ct)
    {
        var redovi = ChangeTracker.Entries<OrderItem>()
            .Where(e => e.State == EntityState.Added && e.Entity.NabavnaCijena is null)
            .Select(e => (Id: e.Entity.ProductId, Postavi: (Action<decimal?>)(c => e.Entity.NabavnaCijena = c)))
            .Concat(ChangeTracker.Entries<StavkaKorpiceNarudzbe>()
                .Where(e => e.State == EntityState.Added && e.Entity.NabavnaCijena is null)
                .Select(e => (Id: e.Entity.ProductId, Postavi: (Action<decimal?>)(c => e.Entity.NabavnaCijena = c))))
            .ToList();
        if (redovi.Count == 0) return;

        var idjevi = redovi.Select(r => r.Id).Distinct().ToList();
        var nabavne = await Products.IgnoreQueryFilters().AsNoTracking()
            .Where(p => idjevi.Contains(p.Id) && p.NabavnaCijena != null)
            .ToDictionaryAsync(p => p.Id, p => p.NabavnaCijena, ct);
        foreach (var (id, postavi) in redovi)
            if (nabavne.TryGetValue(id, out var c)) postavi(c);
    }

    /// <summary>Isto za ambalažu: novi OrderItem bez snimka dobija Product.AmbalazaCijena.</summary>
    private async Task SnimiAmbalazuAsync(CancellationToken ct)
    {
        var redovi = ChangeTracker.Entries<OrderItem>()
            .Where(e => e.State == EntityState.Added && e.Entity.AmbalazaCijena is null)
            .Select(e => e.Entity)
            .ToList();
        if (redovi.Count == 0) return;

        var idjevi = redovi.Select(r => r.ProductId).Distinct().ToList();
        var ambalaze = await Products.IgnoreQueryFilters().AsNoTracking()
            .Where(p => idjevi.Contains(p.Id) && p.AmbalazaCijena != null)
            .ToDictionaryAsync(p => p.Id, p => p.AmbalazaCijena, ct);
        foreach (var r in redovi)
            if (ambalaze.TryGetValue(r.ProductId, out var a)) r.AmbalazaCijena = a;
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(140).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
        });

        b.Entity<Producer>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Village).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.NosilacIme).HasMaxLength(200);
            e.Property(x => x.Bpg).HasMaxLength(20);
            e.Property(x => x.Jmbg).HasMaxLength(13);
            e.Property(x => x.Adresa).HasMaxLength(200);
            e.Property(x => x.ZiroRacun).HasMaxLength(200);
            e.Property(x => x.Banka).HasMaxLength(200);
        });

        b.Entity<OtkupniList>(e =>
        {
            e.Property(x => x.Broj).HasMaxLength(30);
            e.Property(x => x.Napomena).HasMaxLength(1000);
            e.HasIndex(x => x.Broj).IsUnique();
            // Jedan otkupni list po gazdinstvu i sedmici — straža idempotentnosti posla.
            e.HasIndex(x => new { x.ProducerId, x.Godina, x.Sedmica }).IsUnique();
            e.HasOne(x => x.Producer).WithMany().HasForeignKey(x => x.ProducerId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Stavke).WithOne().HasForeignKey(x => x.OtkupniListId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OtkupniListStavka>(e =>
        {
            e.Property(x => x.Naziv).HasMaxLength(200);
            e.Property(x => x.Jedinica).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Naruceno).HasPrecision(12, 3);
            e.Property(x => x.Primljeno).HasPrecision(12, 3);
            e.Property(x => x.Cijena).HasPrecision(12, 2);
        });

        b.Entity<OstatakRobe>(e =>
        {
            e.Property(x => x.Naziv).HasMaxLength(200);
            e.Property(x => x.Jedinica).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Kolicina).HasPrecision(12, 3);
            e.Property(x => x.Otpisano).HasPrecision(12, 3);
            e.Ignore(x => x.Upotrebljivo);
            e.HasIndex(x => new { x.Godina, x.Sedmica, x.ProductId }).IsUnique();
            // Artikal se briše samo meko, pa red ostatka ostaje vezan i za obrisan artikal.
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(220).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(8);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.CategoryId);
            e.HasOne(x => x.Category).WithMany(c => c.Products)
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Producer).WithMany(p => p.Products)
                .HasForeignKey(x => x.ProducerId).OnDelete(DeleteBehavior.Restrict);

            // Bez eksplicitnog HasDefaultValue, EF za NOT NULL string kolonu bez
            // konfigurisanog defaulta generiše migraciju sa DEFAULT '' — a '' nije
            // ispravan naziv enum vrijednosti, pa bi EnumToStringConverter pucao pri
            // čitanju postojećih redova čim migracija dodijeli tu vrijednost. Obican je
            // ispravno stanje za sve postojeće redove (nijedan još nije korpica).
            e.Property(x => x.Boja).HasMaxLength(7);
            e.Property(x => x.NabavnaCijena).HasPrecision(10, 2);
            e.Property(x => x.AmbalazaCijena).HasPrecision(10, 2);
            e.Property(x => x.CijenaPiljara).HasPrecision(10, 2);
            e.Property(x => x.KolicinaMala).HasPrecision(10, 3);
            e.Property(x => x.NajmanjeUKorpici).HasPrecision(10, 3);
            e.Property(x => x.KolicinaSrednja).HasPrecision(10, 3);
            e.Property(x => x.KolicinaVelika).HasPrecision(10, 3);
            e.Property(x => x.TezinaKomada).HasPrecision(10, 3);
            e.Property(x => x.TezinaOd).HasPrecision(10, 3);
            e.Property(x => x.TezinaDo).HasPrecision(10, 3);
            e.Ignore(x => x.KgPoJedinici);
            e.Property(x => x.Vrsta).HasConversion<string>().HasMaxLength(16)
                .HasDefaultValue(VrstaProizvoda.Obican);
            e.Property(x => x.TipKorpice).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Velicina).HasConversion<string>().HasMaxLength(16);

            // Mjeseci kao CSV: Postgres integer[] bi bio prirodniji, ali testovi rade na
            // SQLite koji nema tip niza. Jedan oblik koji radi na oba providera.
            e.Property(x => x.MjeseciGlavni)
                .HasConversion(
                    v => string.Join(',', v),
                    v => string.IsNullOrWhiteSpace(v)
                        ? Array.Empty<int>()
                        : v.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray(),
                    new ValueComparer<int[]>(
                        (a, c) => a!.SequenceEqual(c!),
                        v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
                        v => v.ToArray()))
                .HasMaxLength(60)
                .HasDefaultValue(Array.Empty<int>());
            e.Property(x => x.Mjeseci)
                .HasConversion(
                    v => string.Join(',', v),
                    v => string.IsNullOrWhiteSpace(v)
                        ? Array.Empty<int>()
                        : v.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray(),
                    new ValueComparer<int[]>(
                        (a, c) => a!.SequenceEqual(c!),
                        v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
                        v => v.ToArray()))
                .HasMaxLength(60)
                .HasDefaultValue(Array.Empty<int>());

            e.HasIndex(x => x.Vrsta);

            // Soft delete: removed products are hidden from every query.
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        b.Entity<KorpicaKategorija>(e =>
        {
            e.HasKey(x => new { x.TipKorpice, x.CategoryId });
            e.Property(x => x.TipKorpice).HasConversion<string>().HasMaxLength(16);
            e.HasOne(x => x.Category).WithMany()
                .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SedmicniSadrzaj>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.CiljnaVrijednost).HasPrecision(12, 2);
            e.HasIndex(x => new { x.KorpicaId, x.Godina, x.Sedmica }).IsUnique();
            e.HasIndex(x => new { x.Godina, x.Sedmica });
            e.HasOne(x => x.Korpica).WithMany()
                .HasForeignKey(x => x.KorpicaId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<StavkaSadrzaja>(e =>
        {
            e.Property(x => x.Kolicina).HasPrecision(10, 3);
            e.Property(x => x.JedinicnaCijena).HasPrecision(12, 2);
            e.HasOne(x => x.SedmicniSadrzaj).WithMany(s => s.Stavke)
                .HasForeignKey(x => x.SedmicniSadrzajId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ZamjenaSadrzaja>(e =>
        {
            e.Property(x => x.JedinicnaCijena).HasPrecision(12, 2);
            e.HasOne(x => x.SedmicniSadrzaj).WithMany(s => s.Zamjene)
                .HasForeignKey(x => x.SedmicniSadrzajId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.SedmicniSadrzajId, x.ProductId }).IsUnique();
        });

        b.Entity<IzbjegnutArtikal>(e =>
        {
            e.HasOne(x => x.User).WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.ProductId }).IsUnique();
        });

        b.Entity<StavkaKorpiceNarudzbe>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(8);
            e.Property(x => x.Kolicina).HasPrecision(10, 3);
            e.Property(x => x.JedinicnaCijena).HasPrecision(12, 2);
            e.Property(x => x.NabavnaCijena).HasPrecision(10, 2);
            e.HasOne(x => x.OrderItem).WithMany(i => i.KorpicaStavke)
                .HasForeignKey(x => x.OrderItemId).OnDelete(DeleteBehavior.Cascade);
            // Restrict, ne Cascade: brisanje artikla ne smije obrisati red iz nečije
            // narudžbe. Isto kao na StavkaSadrzaja.
            e.HasOne<Product>().WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.OrderItemId);
        });

        b.Entity<DeliveryZone>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Granica).HasColumnType("text");
            e.Property(x => x.IzvorGranice).HasMaxLength(16).IsRequired().HasDefaultValue(IzvoriGranice.Procjena);
        });

        b.Entity<DeliverySlot>(e =>
        {
            e.Property(x => x.TimeFrom).HasMaxLength(5);
            e.Property(x => x.TimeTo).HasMaxLength(5);
            e.Property(x => x.Label).HasMaxLength(60);
        });

        b.Entity<User>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Pismo).HasConversion<string>().HasMaxLength(16).HasDefaultValue(Pismo.Latinica);
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PreporukaKod).HasMaxLength(8);
            e.Property(x => x.ResetLozinkeHash).HasMaxLength(64);
            // Filter jer većina naloga nema kod; bez njega bi null kodovi branili jedan drugog.
            e.HasIndex(x => x.PreporukaKod).IsUnique().HasFilter("\"PreporukaKod\" IS NOT NULL");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.PreporucioId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Address>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(60);
            e.Property(x => x.PrimalacIme).HasMaxLength(160);
            e.Property(x => x.PrimalacTelefon).HasMaxLength(40);
            // 400 je isto kao Order.DeliveryAddress — adresa putuje odavde u narudžbu,
            // pa kraće polje ovdje bi značilo da se nešto što je stalo u narudžbu
            // ne može sačuvati u adresar.
            e.Property(x => x.FullAddress).HasMaxLength(400).IsRequired();
            e.HasIndex(x => x.UserId, "IX_Addresses_UserId");
            // Najviše jedna glavna adresa po korisniku — brana na nivou baze protiv
            // trke (dupli POST/SetDefault klik) koju handler sam ne može spriječiti.
            // Filter je obavezan: bez njega bi indeks tražio jedinstven UserId preko
            // SVIH redova, što bi zabranilo korisniku više od jedne adrese uopšte.
            e.HasIndex(x => x.UserId, "IX_Addresses_UserId_IsDefault")
                .IsUnique()
                .HasFilter("\"IsDefault\"");
            e.HasOne(x => x.User).WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.DeliveryZone).WithMany()
                .HasForeignKey(x => x.DeliveryZoneId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Driver>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(40);
            // Podrazumijevano true, pa postojeći redovi migracijom postaju aktivni vozači —
            // bez toga bi svi nestali sa dispečerskog ekrana čim migracija prođe.
            e.Property(x => x.Aktivan).HasDefaultValue(true);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Order>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Pismo).HasConversion<string>().HasMaxLength(16).HasDefaultValue(Pismo.Latinica);
            e.Property(x => x.CustomerName).HasMaxLength(160).IsRequired();
            e.Property(x => x.CustomerPhone).HasMaxLength(40);
            e.Property(x => x.PrimalacIme).HasMaxLength(160);
            e.Property(x => x.PrimalacTelefon).HasMaxLength(40);
            e.Property(x => x.CustomerEmail).HasMaxLength(256);
            e.Property(x => x.DeliveryAddress).HasMaxLength(400).IsRequired();
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RazlogNeuspjeha).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.PublicToken).HasMaxLength(32).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.PublicToken).IsUnique();
            e.HasIndex(x => x.CustomerId);
            // Pakerska lista i editor oboje traže narudžbe jedne sedmice.
            e.HasIndex(x => new { x.Godina, x.Sedmica });
            e.HasMany(x => x.Items).WithOne(i => i.Order!)
                .HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.DeliverySlot).WithMany()
                .HasForeignKey(x => x.DeliverySlotId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryZone).WithMany()
                .HasForeignKey(x => x.DeliveryZoneId).OnDelete(DeleteBehavior.Restrict);
            // Ekran pretplate traži njene narudžbe; bez indeksa je to skeniranje svih.
            e.HasIndex(x => x.PretplataId);
            e.Property(x => x.Popust).HasPrecision(10, 2);
            e.Property(x => x.PoeniPopust).HasPrecision(10, 2);
            e.Property(x => x.PromoKod).HasMaxLength(30);
            // Kod se ne briše dok ga neka narudžba pamti; ugasi se preko Aktivan.
            e.HasOne<PromoKod>().WithMany()
                .HasForeignKey(o => o.PromoKodId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(o => o.PromoKodId);
        });

        b.Entity<PromoKod>(e =>
        {
            e.Property(x => x.Kod).HasMaxLength(30).IsRequired();
            e.HasIndex(x => x.Kod).IsUnique();
            e.Property(x => x.Opis).HasMaxLength(200).IsRequired();
            e.Property(x => x.Tip).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Vrijednost).HasPrecision(10, 2);
            e.Property(x => x.MinIznos).HasPrecision(10, 2);
        });

        b.Entity<Pretplata>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Plan).HasConversion<string>().HasMaxLength(16).HasDefaultValue(PlanPretplate.Nedjeljna);
            e.Property(x => x.DeliveryAddress).HasMaxLength(400).IsRequired();
            e.Property(x => x.Napomena).HasMaxLength(1000);
            e.HasIndex(x => x.UserId);
            // Posao svakih 15 minuta traži pretplate koje rade — bez ovoga je to redovno
            // skeniranje cijele tabele.
            e.HasIndex(x => x.Status);
            // Jedan kupac, jedna korpica, jedna pretplata — ali OTKAZANE se ne broje, da se
            // kupac smije vratiti na isti paket. Filter je obavezan baš zbog toga: bez njega
            // bi otkazana pretplata zauvijek zaključala taj paket za tog kupca.
            e.HasIndex(x => new { x.UserId, x.ProductId }, "IX_Pretplate_UserId_ProductId_Aktivne")
                .IsUnique()
                .HasFilter("\"Status\" <> 'Otkazana'");
            e.HasOne(x => x.User).WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            // Restrict kao i svuda: proizvod, zona i termin se ne brišu ispod pretplate.
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryZone).WithMany()
                .HasForeignKey(x => x.DeliveryZoneId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliverySlot).WithMany()
                .HasForeignKey(x => x.DeliverySlotId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SadrzajSajta>(e =>
        {
            e.ToTable("SadrzajSajta");
            e.Property(x => x.Telefon).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(120);
            e.Property(x => x.Adresa).HasMaxLength(200);
            e.Property(x => x.Podrucje).HasMaxLength(120);
        });

        b.Entity<PoeniStavka>(e =>
        {
            e.Property(x => x.Vrsta).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Razlog).HasMaxLength(200);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.OrderId);
            // Dvije istovremene promjene statusa bi obje prošle AnyAsync provjeru; jedinstven
            // par (narudžba, vrsta) je zadnja brana protiv dvostrukog upisa iste nagrade/povrata.
            e.HasIndex(x => new { x.OrderId, x.Vrsta }).IsUnique().HasFilter("\"OrderId\" IS NOT NULL AND \"Vrsta\" <> 'Korekcija'");
            // Korekcija je izuzeta: za istu narudžbu je smije biti više ručnih ispravki.
            // Nagrada za preporuku jednom po preporučenom: AnyAsync ne hvata dvije istovremene
            // isporuke različitih narudžbi, pa to čuva baza. Drugi indeks je par (PreporuceniId, Vrsta)
            // jer oba reda (PreporukaNovi i PreporukaPreporucio) nose isti PreporuceniId.
            // Imenovan indeks: EF indekse prepoznaje po listi kolona, pa bi neimenovan drugi
            // HasIndex(UserId) pregazio običan indeks iznad koji koristi StanjeAsync.
            e.HasIndex(x => x.UserId, "IX_PoeniStavke_UserId_PreporukaNovi")
                .IsUnique().HasFilter("\"Vrsta\" = 'PreporukaNovi'");
            e.HasIndex(x => new { x.PreporuceniId, x.Vrsta }).IsUnique().HasFilter("\"PreporuceniId\" IS NOT NULL");
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Order>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.SetNull);
            // PreporuceniId namjerno bez FK: brisanje preporučenog ne smije brisati tuđu nagradu.
        });

        b.Entity<PrijavaNovosti>(e =>
        {
            e.ToTable("PrijaveNovosti");
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<Slika>(e =>
        {
            e.Property(x => x.Kljuc).HasMaxLength(200).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
            e.Property(x => x.Podaci).IsRequired();
            e.HasIndex(x => x.Kljuc).IsUnique();
            // Proizvod se nikad ne briše fizički (meko brisanje), pa veza ne treba kaskadu.
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.ProductId);
        });

        b.Entity<Podesavanja>(e =>
        {
            e.ToTable("Podesavanja", t => t.HasCheckConstraint("CK_Podesavanja_JedanRed",
                $"\"Id\" = '{Domain.Entities.Podesavanja.JediniId.ToString().ToUpperInvariant()}'"));
            e.Property(x => x.KoeficijentVrijednosti).HasPrecision(6, 3);
            e.Property(x => x.MinimalnaMarza).HasPrecision(5, 3);
            e.Property(x => x.PopustNedjeljna).HasPrecision(5, 3);
            e.Property(x => x.PopustMjesecna).HasPrecision(5, 3);
            e.Property(x => x.PopustTriMjeseca).HasPrecision(5, 3);
            e.Property(x => x.VrijednostPoenaKM).HasPrecision(8, 3);
            e.Property(x => x.PragPriKraju).HasPrecision(10, 2);
            e.Property(x => x.VrijemeIsporukeRezerva).HasMaxLength(5).IsRequired();
            e.Property(x => x.GradDostave).HasMaxLength(100).IsRequired();
            e.Property(x => x.DostavaSaKorpicom).HasPrecision(10, 2);
            e.Property(x => x.DostavaBezKorpice).HasPrecision(10, 2).HasDefaultValue(5m);
            e.Property(x => x.MinimalnaNarudzba).HasPrecision(10, 2);
            e.Property(x => x.FiskalStopaPdv).HasPrecision(5, 2).HasDefaultValue(17m);
            e.Property(x => x.FiskalOznakaPdv).HasMaxLength(10).IsRequired().HasDefaultValue("E");
            e.Property(x => x.FiskalOznakaBezPdv).HasMaxLength(10).IsRequired().HasDefaultValue("A");
            e.Property(x => x.ObavRadniciPrimaoci).HasMaxLength(1000).IsRequired().HasDefaultValue("");
            e.Property(x => x.ObavVozacPlanSat).HasDefaultValue(17);
        });

        b.Entity<EmailPoruka>(e =>
        {
            e.Property(x => x.Primalac).HasMaxLength(256).IsRequired();
            e.Property(x => x.PrimalacIme).HasMaxLength(160);
            e.Property(x => x.Naslov).HasMaxLength(300).IsRequired();
            e.Property(x => x.Html).IsRequired();
            e.Property(x => x.Vrsta).HasMaxLength(40).IsRequired();
            e.Property(x => x.Kljuc).HasMaxLength(400);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.ZadnjaGreska).HasMaxLength(1000);
            e.Property(x => x.DobavljacId).HasMaxLength(200);
            e.Property(x => x.Transport).HasMaxLength(20);
            e.HasIndex(x => x.Kljuc).IsUnique().HasFilter("\"Kljuc\" IS NOT NULL");
            e.HasIndex(x => new { x.Status, x.SljedeciPokusaj });
            e.HasIndex(x => x.Kreirana);
            e.HasIndex(x => x.KampanjaId);
        });

        b.Entity<EmailKampanja>(e =>
        {
            e.Property(x => x.Naslov).HasMaxLength(200).IsRequired();
            e.Property(x => x.Tekst).HasMaxLength(10000).IsRequired();
            e.Property(x => x.Grupa).HasMaxLength(20).IsRequired();
            e.Property(x => x.GrupaOpis).HasMaxLength(200).IsRequired();
        });

        b.Entity<BlokSadrzaja>(e =>
        {
            // Dužine prate validator (SacuvajSekcijuValidator).
            e.Property(x => x.Sekcija).HasMaxLength(40).IsRequired();
            e.Property(x => x.Ikona).HasMaxLength(40);
            e.Property(x => x.Naslov).HasMaxLength(200);
            e.Property(x => x.Tekst).HasMaxLength(1000);
            e.Property(x => x.Dugme).HasMaxLength(60);
            e.Property(x => x.Link).HasMaxLength(300);
            e.Property(x => x.SlikaUrl).HasMaxLength(300);
            e.Property(x => x.Boja).HasMaxLength(7);
            e.Property(x => x.BojaTeksta).HasMaxLength(7);
            e.Property(x => x.NaslovEn).HasMaxLength(200);
            e.Property(x => x.TekstEn).HasMaxLength(1000);
            e.Property(x => x.DugmeEn).HasMaxLength(60);
            e.HasIndex(x => new { x.Sekcija, x.Redoslijed });
        });

        b.Entity<Utisak>(e =>
        {
            // Dužine prate validator (UtisakInputValidator) — baza je zadnja brana, ne prva.
            e.Property(x => x.Ime).HasMaxLength(60).IsRequired();
            e.Property(x => x.Mjesto).HasMaxLength(60).IsRequired();
            e.Property(x => x.Tekst).HasMaxLength(500).IsRequired();
            // Javna lista filtrira po Objavljen i sortira po Redoslijed.
            e.HasIndex(x => new { x.Objavljen, x.Redoslijed });
            e.HasOne(x => x.Ocjena).WithMany()
                .HasForeignKey(x => x.OcjenaId).OnDelete(DeleteBehavior.SetNull);
            // Od jedne ocjene najviše jedan utisak; filter jer je većina utisaka bez ocjene.
            e.HasIndex(x => x.OcjenaId).IsUnique().HasFilter("\"OcjenaId\" IS NOT NULL");
        });

        b.Entity<OcjenaIsporuke>(e =>
        {
            e.Property(x => x.Komentar).HasMaxLength(1000).IsRequired();
            // Jedna ocjena po narudžbi — i brana za dva istovremena zahtjeva.
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasOne(x => x.Order).WithOne(o => o.Ocjena)
                .HasForeignKey<OcjenaIsporuke>(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Kreirana);
        });

        b.Entity<Recept>(e =>
        {
            e.Property(x => x.Naslov).HasMaxLength(120).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(140).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Opis).HasMaxLength(500).IsRequired();
            e.Property(x => x.SlikaUrl).HasMaxLength(500);
            e.Property(x => x.Koraci).HasMaxLength(8000).IsRequired();
            e.Property(x => x.Tezina).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => x.Objavljen);
            e.HasMany(x => x.Sastojci).WithOne(s => s.Recept!)
                .HasForeignKey(s => s.ReceptId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ReceptSastojak>(e =>
        {
            e.Property(x => x.Naziv).HasMaxLength(100).IsRequired();
            e.Property(x => x.Kolicina).HasMaxLength(40).IsRequired();
            // Proizvod se može izgubiti ispod recepta — sastojak tada samo ostane bez dugmeta.
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Analiza>(e =>
        {
            e.Property(x => x.Uzorak).HasMaxLength(120).IsRequired();
            e.Property(x => x.Laboratorija).HasMaxLength(120).IsRequired();
            e.Property(x => x.BrojIzvjestaja).HasMaxLength(60).IsRequired();
            e.Property(x => x.Ispitano).HasMaxLength(300).IsRequired();
            e.Property(x => x.Napomena).HasMaxLength(1000).IsRequired();
            e.Property(x => x.PdfUrl).HasMaxLength(500);
            e.Property(x => x.Rezultat).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Objavljena, x.DatumUzorkovanja });
            // Nalaz ne smije nestati ispod proizvođača — brisanje proizvođača se odbija (409).
            e.HasOne(x => x.Producer).WithMany()
                .HasForeignKey(x => x.ProducerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<PrijavaSezone>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(120).IsRequired();
            e.Property(x => x.TipKorpice).HasConversion<string>().HasMaxLength(16);
            // Jedna NEOBAVIJEŠTENA prijava po adresi i vrsti; obaviještene ostaju kao evidencija,
            // pa se ista adresa za sljedeću sezonu prijavljuje ponovo (filter je load-bearing).
            e.HasIndex(x => new { x.Email, x.TipKorpice }).IsUnique().HasFilter("\"ObavijestenAt\" IS NULL");
        });

        b.Entity<PartnerPrijava>(e =>
        {
            e.Property(x => x.Ime).HasMaxLength(80).IsRequired();
            e.Property(x => x.Gazdinstvo).HasMaxLength(120).IsRequired();
            e.Property(x => x.Mjesto).HasMaxLength(80).IsRequired();
            e.Property(x => x.Telefon).HasMaxLength(30).IsRequired();
            e.Property(x => x.Email).HasMaxLength(120).IsRequired();
            e.Property(x => x.Proizvodi).HasMaxLength(1000).IsRequired();
            e.Property(x => x.AdminNapomena).HasMaxLength(1000).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.HasIndex(x => new { x.Status, x.Kreirana });
        });

        b.Entity<OrderItem>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Unit).HasConversion<string>().HasMaxLength(8);
            e.Ignore(x => x.LineTotal);
            e.Property(x => x.NabavnaCijena).HasPrecision(10, 2);
            e.Property(x => x.AmbalazaCijena).HasPrecision(10, 2);
        });

        b.Entity<VrstaTroska>(e =>
        {
            e.Property(x => x.Naziv).HasMaxLength(80).IsRequired();
            e.HasIndex(x => x.Naziv).IsUnique();
        });

        b.Entity<Trosak>(e =>
        {
            e.Property(x => x.Opis).HasMaxLength(300);
            e.Property(x => x.RacunUrl).HasMaxLength(500);
            e.Property(x => x.Iznos).HasPrecision(12, 2);
            e.HasIndex(x => x.Datum);
            e.HasOne(x => x.Vrsta).WithMany().HasForeignKey(x => x.VrstaTroskaId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PonavljajuciTrosak>(e =>
        {
            e.Property(x => x.Opis).HasMaxLength(300);
            e.Property(x => x.Iznos).HasPrecision(12, 2);
            e.HasOne(x => x.Vrsta).WithMany().HasForeignKey(x => x.VrstaTroskaId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<FiskalniRacun>(e =>
        {
            e.Property(x => x.Vrsta).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Iznos).HasPrecision(12, 2);
            e.Property(x => x.NacinPlacanja).HasMaxLength(30);
            e.Property(x => x.Dobavljac).HasMaxLength(60);
            e.Property(x => x.Broj).HasMaxLength(100);
            e.Property(x => x.Brojac).HasMaxLength(60);
            e.Property(x => x.QrSadrzaj).HasMaxLength(2000);
            e.Property(x => x.VerifikacijaUrl).HasMaxLength(1000);
            e.Property(x => x.Zurnal).HasMaxLength(8000);
            e.Property(x => x.ZadnjaGreska).HasMaxLength(1000);
            // Jedan važeći (nerefundiran) prometni račun po narudžbi i najviše jedna refundacija po
            // prometnom. Ispravka vozača (isporučena → neuspjela → isporučena) pravi drugi par.
            e.HasIndex(x => x.OrderId).IsUnique()
                .HasFilter("\"Vrsta\" = 'Promet' AND NOT \"Refundiran\"")
                .HasDatabaseName("IX_FiskalniRacuni_OrderId_VazeciPromet");
            e.HasIndex(x => x.RefundiraniRacunId).IsUnique().HasFilter("\"RefundiraniRacunId\" IS NOT NULL");
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Order).WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CijenaGoriva>(e =>
        {
            e.Property(x => x.CijenaPoLitru).HasPrecision(8, 3);
            e.Property(x => x.PotrosnjaL100km).HasPrecision(6, 2);
            e.HasIndex(x => x.VaziOd).IsUnique();
        });

        b.Entity<DnevnaVoznja>(e =>
        {
            e.Property(x => x.ProcjenaIzvor).HasMaxLength(16);
            e.Property(x => x.ProcjenaPotpis).HasMaxLength(64);
            e.Property(x => x.PlacenoGorivo).HasPrecision(10, 2);
            e.Ignore(x => x.PredjenoKm);
            e.Property(x => x.PredanoGotovine).HasPrecision(10, 2);
            e.Property(x => x.Litara).HasPrecision(8, 2);
            e.Property(x => x.Napomena).HasMaxLength(300);
            e.Property(x => x.PlacenoUnio).HasMaxLength(10);
            e.HasIndex(x => new { x.DriverId, x.Datum }).IsUnique();
            e.HasIndex(x => x.Datum);
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<DeliveryRoute>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.Naziv).HasMaxLength(100).IsRequired();
            e.Property(x => x.IzvorRedoslijeda).HasMaxLength(16);
            // Namjerno BEZ indeksa na (DriverId, Date) — više ruta po danu je sad
            // očekivano stanje otkad se dodjela dijeli po zonama; stari indeks je
            // implicirao "jedan red po vozaču i danu" i zato je uklonjen.
            e.HasOne(x => x.Driver).WithMany(d => d.Routes)
                .HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DeliveryZone).WithMany()
                .HasForeignKey(x => x.DeliveryZoneId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Stops).WithOne(s => s.Route!)
                .HasForeignKey(s => s.RouteId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RouteStop>(e =>
        {
            e.HasOne(x => x.Order).WithMany()
                .HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);

            // (RouteId, Sequence) is unique, but deliberately not configured here: it has to
            // be DEFERRABLE INITIALLY DEFERRED, which the Npgsql fluent API cannot express, so
            // it lives as raw SQL in the RouteStopSequenceUnique migration. Do not "fix" that
            // by adding HasIndex(...).IsUnique() — renumbering open stops permutes one range
            // of numbers, and a per-statement check would reject every re-optimization.
        });

        b.Entity<GuestOrderRequest>(b =>
        {
            b.Property(r => r.Token).HasMaxLength(32).IsRequired();
            b.Property(r => r.Pismo).HasConversion<string>().HasMaxLength(16).HasDefaultValue(Pismo.Latinica);
            b.HasIndex(r => r.Token).IsUnique();
            b.HasIndex(r => r.ExpiresAt);
            b.Property(r => r.CustomerEmail).IsRequired();
            b.Property(r => r.Subtotal).HasPrecision(10, 2);
            b.Property(r => r.DeliveryFee).HasPrecision(10, 2);
            b.Property(r => r.TotalAmount).HasPrecision(10, 2);
            b.Property(r => r.Popust).HasPrecision(10, 2);
            b.Property(r => r.PromoKod).HasMaxLength(30);
            // Zahtjev živi 15 minuta; brisanje koda ga ne smije oboriti, samo gubi vezu.
            b.HasOne<PromoKod>().WithMany()
                .HasForeignKey(r => r.PromoKodId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(r => r.PromoKodId);
            b.HasOne(r => r.DeliveryZone).WithMany()
                .HasForeignKey(r => r.DeliveryZoneId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(r => r.DeliverySlot).WithMany()
                .HasForeignKey(r => r.DeliverySlotId).OnDelete(DeleteBehavior.Restrict);
            b.HasMany(r => r.Items)
                .WithOne(i => i.Request!)
                .HasForeignKey(i => i.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<GuestOrderRequestItem>(b =>
        {
            b.Property(i => i.Unit).HasConversion<string>().HasMaxLength(8);
            b.Property(i => i.UnitPrice).HasPrecision(10, 2);
            b.Property(i => i.Quantity).HasPrecision(10, 3);
        });

        b.Entity<Magacin>(e =>
        {
            // Ime u jednini, jer ovo nije zbirka nego jedna vrijednost — i CHECK koji to
            // čini pravilom baze, a ne dogovorom: samo Magacin.JediniId smije postojati.
            e.ToTable("Magacin", t => t.HasCheckConstraint(
                "CK_Magacin_JedanRed", $"\"Id\" = '{Domain.Entities.Magacin.JediniId}'"));
            e.Property(x => x.Naziv).HasMaxLength(160).IsRequired();
        });

        // One convention for all money/quantity columns.
        foreach (var property in b.Model.GetEntityTypes()
                     .SelectMany(t => t.GetProperties())
                     .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            if (property.GetPrecision() == null)
            {
                property.SetPrecision(12);
                property.SetScale(2);
            }
        }
    }
}
