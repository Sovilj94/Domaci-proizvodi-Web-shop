import { Suspense } from "react";
import type { Metadata } from "next";
import { Spajz } from "@/components/spajz/spajz";
import { LoadingBlock } from "@/components/ui/spinner";
import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { stranica } from "@/lib/seo/metadata";
import { Podaci } from "@/lib/seo/podaci";

export const metadata: Metadata = stranica({
  naslov: "Špajz",
  opis: "Domaći sir i mliječni proizvodi, med, ajvar i zimnica sa Manjače — naruči uz korpicu, dostava u Banjoj Luci.",
  putanja: "/spajz",
});

const jedan = (v: string | string[] | undefined) => (Array.isArray(v) ? v[0] : v);

/**
 * Špajz (R3) — dodaci uz korpicu: mliječno, med, zimnica. Voće i povrće su samo u korpicama.
 *
 * Kategorije, izdvojeni i proizvodi izabrane kategorije/pretrage stižu već u HTML-u
 * (lib/seo/podaci.tsx). Upit se slaže kao u `Spajz` (ista kategorija „korpice", isti trim
 * pretrage) da ključ bude isti. Čitanje `searchParams` čini stranicu dinamičkom, pa
 * `useSearchParams()` radi i na serveru umjesto da ostavi Suspense spinner.
 */
export default async function SpajzPage({
  searchParams,
}: {
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const sp = await searchParams;
  const kategorija = jedan(sp.category) ?? null;
  const pretraga = (jedan(sp.search) ?? "").trim();
  const upit = {
    category: kategorija === "korpice" ? undefined : (kategorija ?? undefined),
    search: pretraga || undefined,
  };
  const [kategorije, izdvojeni, proizvodi, korpice] = await Promise.all([
    seoApi.kategorije(),
    seoApi.proizvodi({ featured: true }),
    seoApi.proizvodi(upit),
    seoApi.korpice(),
  ]);

  return (
    <Podaci
      unosi={[
        [queryKeys.categories(), kategorije],
        [queryKeys.products({ featured: true }), izdvojeni],
        [queryKeys.products(upit), proizvodi],
        [queryKeys.korpiceLista(), korpice],
      ]}
    >
      <Suspense fallback={<LoadingBlock />}>
        <Spajz />
      </Suspense>
    </Podaci>
  );
}
