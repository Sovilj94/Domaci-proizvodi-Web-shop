import { queryKeys } from "@/lib/api/hooks";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import ReceptiStrana from "./recepti-strana";

/** Lista recepata stiže već u HTML-u (lib/seo/podaci.tsx); stranica je klijentska. */
export default async function Page() {
  return (
    <Podaci unosi={[[queryKeys.recepti(), await seoApi.recepti()]]}>
      <ReceptiStrana />
    </Podaci>
  );
}
