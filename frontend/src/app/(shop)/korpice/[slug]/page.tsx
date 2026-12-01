import { queryKeys } from "@/lib/api/hooks";
import { jeVrsta } from "@/lib/planovi";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import KorpiceStrana from "./korpice-strana";

/**
 * Izbor korpice (`/korpice/povrce|voce`): lista korpica stiže već u HTML-u (lib/seo/podaci.tsx).
 * `searchParams` čini stranicu dinamičkom — inače `useSearchParams()` u `IzborKorpice` na
 * serveru ostavi samo Suspense spinner i sadržaj opet ne bi bio u HTML-u.
 */
export default async function Page({
  params,
  searchParams,
}: {
  params: Promise<{ slug: string }>;
  searchParams: Promise<Record<string, string | string[] | undefined>>;
}) {
  const [{ slug }] = await Promise.all([params, searchParams]);
  const korpice = jeVrsta(slug) ? await seoApi.korpice() : null;
  return (
    <Podaci unosi={[[queryKeys.korpiceLista(), korpice]]}>
      <KorpiceStrana />
    </Podaci>
  );
}
