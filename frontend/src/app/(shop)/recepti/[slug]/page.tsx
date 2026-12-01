import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import ReceptStrana from "./recept-strana";

/** Recept stiže već u HTML-u (lib/seo/podaci.tsx); stranica je klijentska. */
export default async function Page({ params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const { data: r } = await seoApi.recept(slug);
  return (
    <Podaci unosi={[[queryKeys.recept(slug), r]]}>
      <ReceptStrana />
    </Podaci>
  );
}
