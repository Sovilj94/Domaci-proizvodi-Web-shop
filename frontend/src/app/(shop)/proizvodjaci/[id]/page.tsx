import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import DomacinStrana from "./domacin-strana";

/** Domaćin, njegovi proizvodi i analize stižu već u HTML-u (lib/seo/podaci.tsx); stranica je klijentska. */
export default async function Page({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const [{ data: d }, proizvodi, analize] = await Promise.all([
    seoApi.producer(id),
    seoApi.proizvodi({ producer: id }),
    seoApi.analize(id),
  ]);
  return (
    <Podaci
      unosi={[
        [queryKeys.producer(id), d],
        [queryKeys.products({ producer: id }), proizvodi],
        [queryKeys.analize(id), analize],
      ]}
    >
      <DomacinStrana />
    </Podaci>
  );
}
