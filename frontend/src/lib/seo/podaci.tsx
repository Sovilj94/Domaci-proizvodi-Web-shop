import { dehydrate, HydrationBoundary, QueryClient, type QueryKey } from "@tanstack/react-query";

/** Ključ upita i podaci koje je server već učitao (null = nije uspio, klijent učitava sam). */
export type Unos = readonly [QueryKey, unknown];

/**
 * Daje klijentskim stranicama podatke već u HTML-u: server ih upiše u TanStack Query keš
 * pod ISTIM ključem koji koristi hook (lib/api/hooks → queryKeys), pa komponenta odmah
 * iscrta sadržaj umjesto spinnera. To vide pretraživači i pregledi linkova (Facebook,
 * Viber) koji ne izvršavaju JavaScript.
 *
 * Ključ koji se ne poklapa sa hookom ne kvari ništa — klijent tada učita podatke sam, kao
 * prije. Podaci koji zavise od sata (sedmica, termini dostave) NE idu ovuda: server ih
 * formatira u UTC-u, pregledač u lokalnom vremenu, i tekst se ne bi poklopio pri hidrataciji.
 */
export function Podaci({ unosi, children }: { unosi: Unos[]; children: React.ReactNode }) {
  const qc = new QueryClient();
  for (const [kljuc, data] of unosi) if (data != null) qc.setQueryData(kljuc, data);
  return <HydrationBoundary state={dehydrate(qc)}>{children}</HydrationBoundary>;
}
