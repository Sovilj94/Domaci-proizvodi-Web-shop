# Simulacija poslovanja (samo lokalna baza)

Briše istoriju poslovanja i upisuje simulaciju zadnjih 12 mjeseci: 52 zaključene sedmice i otvorenu
sedmicu. Služi za razvoj i demo ekrana Pregled, Poslovanje, Nabavka i Narudžbe. Nije dio aplikacije i
ne ide na produkciju. Odbija svaku konekciju koja nije `localhost`.

```bash
# API ugasi dok traje — njegovi poslovi (objava korpica, pretplatne narudžbe) pišu u istu bazu
pg_dump … > backup.dump        # po želji: brisanje je nepovratno
dotnet run --project tools/simulacija -- --da
```

**Briše:** narudžbe i stavke, pretplate, sadržaje korpica, rute i vožnje, fiskalne račune, ocjene,
poene, otkupne listove, troškove (i ponavljajuće), mejlove i kampanje, prijave.
**Ostaje:** katalog, korpice i njihove kategorije, kupci sa adresama, zone, termini, vozači,
podešavanja, sadržaj sajta, recepti, promo kodovi, utisci (veza na ocjenu se gubi).

**Šta upisuje** (sjeme slučajnosti je fiksno, pa je rezultat isti za istu bazu i isti dan):
- Kupci stižu postepeno: 20 na početku, ostali kroz godinu. Svaki ima svoj dan dostave (zone su
  podijeljene na dane), veličinu korpice i sklonost naručivanju. Rijetko neko ode.
- Sedmično narudžbi po mjesecu isporuke: 14 u decembru, rast kroz proljeće, 58 u novembru.
- Sadržaj korpica svake sedmice sastavlja generator aplikacije (sezona mjeseca, potražnja prethodnih
  sedmica). Voće samo u sezoni iz Podešavanja; voćne pretplate van sezone su na pauzi.
- Do ~38 % narudžbi su pretplate (sedmična / mjesečna / tri mjeseca), otkazuju se tek poslije obaveze.
  Za otvorenu sedmicu narudžbe iz pretplata ne pravi: to radi API kad dođe vrijeme.
- 3 % otkazanih, 5 % neuspjelih dostava, 22 % isporučenih dobije ocjenu.
- Rute po danu dostave (kombi na do 28 stanica), dnevne vožnje sa kilometražom, točenjem i predatom
  gotovinom; ponavljajući i jednokratni troškovi.
- Cijene su današnje iz kataloga; nabavnu cijenu i ambalažu snima `AppDbContext`, kao u pravoj prodaji.
