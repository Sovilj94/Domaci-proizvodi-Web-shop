import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import ProizvodStrana from "./proizvod-strana";

/** Proizvod i slični proizvodi stižu već u HTML-u (lib/seo/podaci.tsx); stranica je klijentska. */
export default async function Page({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const { data: p } = await seoApi.product(slug);
  const slicni = p ? { category: p.categorySlug } : null;
  return (
    <Podaci
      unosi={[
        [queryKeys.product(slug), p],
        ...(slicni ? [[queryKeys.products(slicni), await seoApi.proizvodi(slicni)] as const] : []),
      ]}
    >
      <ProizvodStrana />
    </Podaci>
  );
}
