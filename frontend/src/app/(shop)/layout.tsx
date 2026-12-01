import { ShopNavbar } from "@/components/layout/shop-navbar";
import { TrakaRoka } from "@/components/layout/traka-roka";
import { ShopFooter } from "@/components/layout/shop-footer";
import { CartDrawer } from "@/components/shop/cart-drawer";
import { JezikProvider } from "@/components/jezik/jezik-provider";
import { JsonLd, sajtLd } from "@/lib/seo/json-ld";
import { seoApi } from "@/lib/seo/api";
import { Podaci } from "@/lib/seo/podaci";
import { queryKeys } from "@/lib/api/hooks";

/**
 * Raspored po uzoru na farmit (R1): zaglavlje, krem traka roka (osim na početnoj), sadržaj,
 * footer. Traka kategorija i donja mobilna traka su uklonjene — kategorije su u Špajzu,
 * a mobilna navigacija je meni preko cijelog ekrana (MobilniMeni).
 *
 * Traka roka NIJE u <header>-u i ne lijepi se: ljepljivi elementi stranica (`top-[88px]`,
 * `lg:top-28`) računaju samo visinu zaglavlja (72px / 96px).
 */
export default async function ShopLayout({ children }: { children: React.ReactNode }) {
  const [sadrzaj, blokovi] = await Promise.all([seoApi.sadrzajSajta(), seoApi.blokovi()]);
  return (
    // Kontakt (footer, /o-nama, pitanja) i blokovi sadržaja (hero, kartice, pločice) stižu već u
    // HTML-u svake javne stranice (lib/seo/podaci.tsx).
    <Podaci
      unosi={[
        [queryKeys.sadrzajSajta(), sadrzaj],
        [queryKeys.blokoviSadrzaja(), blokovi],
      ]}
    >
      {/* schema.org GroceryStore + WebSite (sa pretragom Špajza) na svakoj javnoj stranici. */}
      <JsonLd data={sajtLd(sadrzaj?.telefon)} />
      <ShopNavbar />
      <TrakaRoka />
      <main className="flex-1">{children}</main>
      <ShopFooter />
      <CartDrawer />
      <JezikProvider />
    </Podaci>
  );
}
