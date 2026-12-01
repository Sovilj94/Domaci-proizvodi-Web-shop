import type { OstatakPakerske, OtkupniList, StavkaPakerske } from "@/lib/api/contracts";

/** Jedan red spiska za nabavku: koliko čega treba, bez obzira od koga se kupuje. */
export interface RedNabavke {
  artikal: string;
  jedinica: string;
  /** Koliko treba KUPITI — već umanjeno za upotrebljiv ostatak prethodne sedmice. */
  kolicina: number;
  /** Dio narudžbi koji pokriva ostatak prethodne sedmice (ne kupuje se). */
  odOstatka: number;
  artikalObrisan: boolean;
  /** Nabavna vrijednost reda; null kad nijedan dio nema nabavnu cijenu. */
  trosak: number | null;
  kategorija: string;
  /** Grupa nabavke (Povrće, Voće, … ili Špajz) — dolazi sa servera, vidi StavkaPakerske.grupa. */
  grupa: string;
  redGrupe: number;
}

/** Grupa spiska: artikli jedne vrste robe, uz zbir nabavne vrijednosti. */
export interface GrupaNabavke {
  naziv: string;
  redovi: RedNabavke[];
  /** Zbir nabavne vrijednosti grupe; null kad nijedan red nema nabavnu cijenu. */
  trosak: number | null;
}

/** Ostatak koji još niko nije pregledao — nabavka ga ne smije prećutati. */
export function nepregledaniOstaci(ostaci: OstatakPakerske[] | undefined): OstatakPakerske[] {
  return (ostaci ?? []).filter((o) => o.provjerenoAt == null);
}

const zaokruzi = (x: number, decimala = 3) => Math.round(x * 10 ** decimala) / 10 ** decimala;

/**
 * Spisak robe za nabavku: isti artikal (naziv + jedinica) u jednom redu, ma od kog
 * proizvođača dolazio — nabavljača zanima šta i koliko, ne gazdinstvo. Redovi po nazivu.
 */
export function spisakRobe(stavke: StavkaPakerske[]): RedNabavke[] {
  const redovi = new Map<string, RedNabavke>();
  for (const s of stavke) {
    const kljuc = `${s.artikal.toLocaleLowerCase("sr-Latn")}|${s.jedinica}`;
    const r = redovi.get(kljuc) ?? {
      artikal: s.artikal,
      jedinica: s.jedinica,
      kolicina: 0,
      odOstatka: 0,
      artikalObrisan: false,
      trosak: null,
      kategorija: s.kategorija ?? "",
      // Stariji API ne šalje grupu — tada sve ide u „Ostalo", da ključevi i naslovi ne budu prazni.
      grupa: s.grupa || "Ostalo",
      redGrupe: s.redGrupe ?? Number.MAX_SAFE_INTEGER,
    };
    // Kupuje se ono što ostatak ne pokriva; stariji API ne šalje zaNabavku — tada je to sve.
    const kupiti = s.zaNabavku ?? s.kolicina;
    r.kolicina = zaokruzi(r.kolicina + kupiti);
    r.odOstatka = zaokruzi(r.odOstatka + (s.odOstatka ?? 0));
    r.artikalObrisan ||= s.artikalObrisan;
    if (s.nabavnaCijena && s.nabavnaCijena > 0) r.trosak = zaokruzi((r.trosak ?? 0) + kupiti * s.nabavnaCijena, 2);
    redovi.set(kljuc, r);
  }
  return [...redovi.values()].sort((a, b) => a.artikal.localeCompare(b.artikal, "sr-Latn"));
}

/**
 * Spisak razvrstan po vrsti robe: grupe redom kojim ih server rangira (korpice redom tipova,
 * Špajz posljednji), artikli u grupi ostaju po nazivu. Svaki artikal je u tačno jednoj grupi.
 */
export function grupeNabavke(redovi: RedNabavke[]): GrupaNabavke[] {
  const grupe = new Map<string, GrupaNabavke & { red: number }>();
  for (const r of redovi) {
    const g = grupe.get(r.grupa) ?? { naziv: r.grupa, redovi: [], trosak: null, red: r.redGrupe };
    g.redovi.push(r);
    if (r.trosak !== null) g.trosak = zaokruzi((g.trosak ?? 0) + r.trosak, 2);
    g.red = Math.min(g.red, r.redGrupe);
    grupe.set(r.grupa, g);
  }
  return [...grupe.values()]
    .sort((a, b) => a.red - b.red || a.naziv.localeCompare(b.naziv, "sr-Latn"))
    .map(({ naziv, redovi, trosak }) => ({ naziv, redovi, trosak }));
}

/** Nabavka jednog gazdinstva: šta se kod njega uzima, sa zbirom nabavne vrijednosti. */
export interface GrupaGazdinstva {
  /** Id gazdinstva; prazan string za stavke bez gazdinstva (obrisan artikal). */
  proizvodjacId: string;
  naziv: string;
  selo: string;
  telefon?: string;
  redovi: RedNabavke[];
  /** Zbir nabavne vrijednosti; null kad nijedan red nema nabavnu cijenu. */
  trosak: number | null;
}

export const BEZ_GAZDINSTVA = "Bez gazdinstva";

/**
 * Spisak nabavke po gazdinstvu — zna se šta koje gazdinstvo proizvodi, pa se zna po šta se
 * ide kod koga. Gazdinstva po nazivu, artikli u gazdinstvu po nazivu; stavke bez gazdinstva
 * (artikal više nije u katalogu) idu u grupu „Bez gazdinstva" na kraju.
 */
export function poGazdinstvu(stavke: StavkaPakerske[]): GrupaGazdinstva[] {
  const grupe = new Map<string, { glava: StavkaPakerske; stavke: StavkaPakerske[] }>();
  for (const s of stavke) {
    const kljuc = s.proizvodjacId ?? "";
    const g = grupe.get(kljuc) ?? { glava: s, stavke: [] };
    g.stavke.push(s);
    grupe.set(kljuc, g);
  }
  return [...grupe.entries()]
    .map(([id, { glava, stavke: st }]) => {
      const redovi = spisakRobe(st);
      const sCijenom = redovi.filter((r) => r.trosak !== null);
      return {
        proizvodjacId: id,
        naziv: id ? glava.proizvodjac : BEZ_GAZDINSTVA,
        selo: id ? glava.selo : "",
        telefon: id ? (glava.telefon ?? undefined) : undefined,
        redovi,
        trosak: sCijenom.length ? zaokruzi(sCijenom.reduce((a, r) => a + (r.trosak ?? 0), 0), 2) : null,
      };
    })
    .sort((a, b) => Number(!a.proizvodjacId) - Number(!b.proizvodjacId) || a.naziv.localeCompare(b.naziv, "sr-Latn"));
}

/**
 * Kartice ekrana nabavke: svako gazdinstvo iz nabavke plus svako koje ima otkupni list a više
 * nema robe (admin je poslije zaključavanja otkazao njegovu narudžbu). Bez ovoga bi takav list
 * ostao nevidljiv na ekranu — bez upozorenja i osvježavanja — a štampao bi se u „Svi listovi".
 */
export function karticeGazdinstava(grupe: GrupaGazdinstva[], listovi: OtkupniList[]): GrupaGazdinstva[] {
  const ima = new Set(grupe.map((g) => g.proizvodjacId));
  const bezRobe = listovi
    .filter((l) => !ima.has(l.prodavac.id))
    .map((l) => ({
      proizvodjacId: l.prodavac.id,
      naziv: l.prodavac.naziv,
      selo: l.prodavac.selo,
      telefon: l.prodavac.telefon,
      redovi: [] as RedNabavke[],
      trosak: null,
    }));
  return [...grupe, ...bezRobe].sort(
    (a, b) => Number(!a.proizvodjacId) - Number(!b.proizvodjacId) || a.naziv.localeCompare(b.naziv, "sr-Latn"),
  );
}

/** Otkupni listovi za štampu: prazan list (gazdinstvo bez robe) se ne nosi u nabavku. */
export function zaStampu(listovi: OtkupniList[]): OtkupniList[] {
  return listovi.filter((l) => l.stavke.length > 0);
}
