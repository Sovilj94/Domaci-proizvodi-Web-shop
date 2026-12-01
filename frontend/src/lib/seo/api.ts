import type { ApiResponse } from "@/lib/api/envelope";
import type { ProductQuery } from "@/lib/api/endpoints";
import { uLatinicu } from "@/lib/pismo/preslovi";
import type {
  Analiza,
  BlokSadrzaja,
  Category,
  Korpica,
  Producer,
  Product,
  Recept,
  ReceptKratko,
  SadrzajKorpice,
  SadrzajSajta,
  Utisak,
} from "@/types/domain";

/**
 * Serverski pozivi API-ja za SEO: generateMetadata, sitemap, JSON-LD i podaci koje stranica
 * dobija već u HTML-u (vidi lib/seo/podaci.tsx). Odvojeno od `lib/api/client.ts` jer onaj
 * čita localStorage i pismo pregledača.
 *
 * Svaki poziv je „najbolji pokušaj": kratak timeout i null na bilo kakvu grešku. Render free
 * se budi i do minute, a metadata koja čeka API zadržava cijelu stranicu — bolje je vratiti
 * opšti naslov nego da kupac gleda praznu stranicu.
 */
const API_URL = (process.env.NEXT_PUBLIC_API_URL || process.env.NEXT_PUBLIC_API_BASE_URL || "http://localhost:5080").replace(
  /\/+$/,
  "",
);

const TIMEOUT_MS = 4000;
/*
 * Ovi podaci ne idu samo u metadata nego i u HTML stranice, a kupac ih odatle vidi kao svježe
 * (TanStack Query ih ne povlači ponovo dok ne zastare) — cijena i stanje ne smiju kasniti više
 * od minute.
 */
const REVALIDATE_S = 60;

/**
 * `nema: true` samo kad je API odgovorio 404 — tada stranica smije vratiti pravi 404.
 * Timeout, 5xx ili API koji nije podešen daju `nema: false`: ne znamo, pa ne sudimo.
 */
export type SeoOdgovor<T> = { data: T | null; nema: boolean };

async function seoFetch<T>(path: string): Promise<SeoOdgovor<T>> {
  try {
    const res = await fetch(`${API_URL}${path}`, {
      headers: { Accept: "application/json" },
      signal: AbortSignal.timeout(TIMEOUT_MS),
      next: { revalidate: REVALIDATE_S },
    });
    if (res.status === 404) return { data: null, nema: true };
    if (!res.ok) return { data: null, nema: false };
    const body = (await res.json()) as ApiResponse<T>;
    return { data: body.error ? null : (body.data ?? null), nema: false };
  } catch {
    return { data: null, nema: false };
  }
}

const jedan = async <T,>(path: string) => (await seoFetch<T>(path)).data;
const lista = <T,>(path: string) => jedan<T[]>(path);
const enc = encodeURIComponent;

/** Query string kao u `lib/api/client.ts`: prazne vrijednosti se izostavljaju. */
function saUpitom(path: string, upit: Record<string, string | boolean | undefined>): string {
  const q = new URLSearchParams();
  for (const [k, v] of Object.entries(upit)) if (v !== undefined && v !== "") q.set(k, String(v));
  const s = q.toString();
  return s ? `${path}?${s}` : path;
}

export const seoApi = {
  product: (slug: string) => seoFetch<Product>(`/products/${enc(slug)}`),
  products: () => lista<Product>("/products"),
  /** Isti upit kao `catalogApi.products` — pretraga kucana ćirilicom ide latinicom. */
  proizvodi: (q: ProductQuery) =>
    lista<Product>(saUpitom("/products", { ...q, search: q.search ? uLatinicu(q.search) : undefined })),
  kategorije: () => lista<Category>("/categories"),
  producer: (id: string) => seoFetch<Producer>(`/producers/${enc(id)}`),
  producers: () => lista<Producer>("/producers"),
  recept: (slug: string) => seoFetch<Recept>(`/recepti/${enc(slug)}`),
  recepti: () => lista<ReceptKratko>("/recepti"),
  korpice: () => lista<Korpica>("/korpice"),
  sadrzajKorpice: (slug: string) => jedan<SadrzajKorpice>(`/korpice/${enc(slug)}/sadrzaj`),
  sadrzajSajta: () => jedan<SadrzajSajta>("/sadrzaj-sajta"),
  blokovi: () => lista<BlokSadrzaja>("/sadrzaj-sajta/blokovi"),
  utisci: () => lista<Utisak>("/utisci"),
  analize: (producer?: string) => lista<Analiza>(saUpitom("/analize", { producer })),
};
