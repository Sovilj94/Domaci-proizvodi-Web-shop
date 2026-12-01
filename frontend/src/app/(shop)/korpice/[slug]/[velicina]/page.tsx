import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import KorpicaStrana from "./korpica-strana";

/**
 * Stranica jedne korpice: lista korpica i sadržaj ove sedmice stižu već u HTML-u
 * (lib/seo/podaci.tsx). Korpica se bira kao u `KorpicaDetalj`. `searchParams` čini stranicu
 * dinamičkom, da `useSearchParams()` (`?plan=`) ne ostavi samo Suspense spinner.
 */
export default async function Page({
  params,
  searchParams,
}: {
  params: Promise<{ slug: string; velicina: string }>;
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const [{ slug, velicina }] = await Promise.all([params, searchParams]);
  const korpice = await seoApi.korpice();
  const korpica = korpice?.find((k) => k.tip === slug && k.velicina === velicina && k.dostupna);
  const sadrzaj = korpica ? await seoApi.sadrzajKorpice(korpica.slug) : null;
  return (
    <Podaci
      unosi={[
        [queryKeys.korpiceLista(), korpice],
        ...(korpica ? [[["korpice", "sadrzaj", korpica.slug], sadrzaj] as const] : []),
      ]}
    >
      <KorpicaStrana />
    </Podaci>
  );
}
