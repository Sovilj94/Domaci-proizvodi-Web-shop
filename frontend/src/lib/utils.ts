import { clsx, type ClassValue } from "clsx";
import { twMerge } from "tailwind-merge";

/** Merge conditional class names and resolve Tailwind conflicts. */
export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs));
}

/**
 * Money in Bosnian convertible marks (BAM), rendered as "1.234,50 KM". Deliberately not
 * `Intl.NumberFormat("bs-BA")`: Chrome ships no `bs` locale data and falls back to "15.00",
 * while Node formats "15,00" — server HTML and the browser disagreed and hydration failed
 * (React #418) on every page with a price.
 */
export function formatPrice(amount: number): string {
  const [cijeli, decimale] = Math.abs(amount).toFixed(2).split(".");
  const grupisano = cijeli.replace(/\B(?=(\d{3})+(?!\d))/g, ".");
  return `${amount < 0 ? "-" : ""}${grupisano},${decimale} KM`;
}

/** "/kg", "/kom", "/l" — the per-unit suffix shown next to a price. */
export function unitSuffix(unit: string): string {
  return `/${unit}`;
}

const dateFmt = new Intl.DateTimeFormat("bs-BA", {
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
});

const dateTimeFmt = new Intl.DateTimeFormat("bs-BA", {
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
});

export function formatDate(iso: string): string {
  return dateFmt.format(new Date(iso));
}

export function formatDateTime(iso: string): string {
  return dateTimeFmt.format(new Date(iso));
}

const WEEKDAYS_BS = [
  "Nedjelja",
  "Ponedjeljak",
  "Utorak",
  "Srijeda",
  "Četvrtak",
  "Petak",
  "Subota",
];

export function weekdayName(dayOfWeek: number): string {
  return WEEKDAYS_BS[dayOfWeek] ?? "";
}

/** Slugify a Latin/BHS string for product/category slugs. */
export function slugify(value: string): string {
  const map: Record<string, string> = {
    č: "c", ć: "c", đ: "dj", š: "s", ž: "z",
    Č: "c", Ć: "c", Đ: "dj", Š: "s", Ž: "z",
  };
  return value
    .split("")
    .map((ch) => map[ch] ?? ch)
    .join("")
    .toLowerCase()
    .trim()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
}
