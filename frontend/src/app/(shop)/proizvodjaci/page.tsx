import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import DomaciniStrana from "./domacini-strana";

/** Lista domaćina stiže već u HTML-u (lib/seo/podaci.tsx); stranica je klijentska. */
export default async function Page() {
  return (
    <Podaci unosi={[[queryKeys.producers(), await seoApi.producers()]]}>
      <DomaciniStrana />
    </Podaci>
  );
}
