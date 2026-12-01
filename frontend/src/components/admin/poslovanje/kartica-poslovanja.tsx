import { promjena } from "@/lib/admin/poslovanje";
import { cn } from "@/lib/utils";

/** ▲/▼ % prema ranijoj vrijednosti; ništa kad ranije nema (0 ili nepoznato). `obrnuto`: rast je loš. */
export function Promjena({
  sada,
  prije,
  tekst,
  obrnuto = false,
  className,
}: {
  sada: number;
  prije: number | undefined;
  tekst?: string;
  obrnuto?: boolean;
  className?: string;
}) {
  const p = prije === undefined ? null : promjena(sada, prije);
  if (p === null) return null;
  const dobro = obrnuto ? p < 0 : p > 0;
  return (
    <span
      className={cn(
        "whitespace-nowrap text-xs font-semibold tabular-nums",
        p === 0 ? "text-muted" : dobro ? "text-brand-700" : "text-red-700",
        className,
      )}
    >
      {p > 0 ? "▲" : p < 0 ? "▼" : "="} {Math.abs(p).toLocaleString("sr-Latn")}%{tekst ? ` ${tekst}` : ""}
    </span>
  );
}

/**
 * Broj sa ▲/▼ % prema prethodnom periodu (`prije`) i, po želji, prema istom periodu prošle godine (`lani`).
 * Poređenje bez ranije vrijednosti se ne prikazuje.
 */
export function KarticaPoslovanja({
  label,
  vrijednost,
  sada,
  prije,
  prijeTekst = "od prošlog mjeseca",
  lani,
  laniTekst = "od iste lani",
  obrnuto = false,
  hint,
}: {
  label: string;
  vrijednost: string;
  sada?: number;
  prije?: number;
  prijeTekst?: string;
  lani?: number;
  laniTekst?: string;
  obrnuto?: boolean;
  hint?: string;
}) {
  const imaPoredjenje =
    sada !== undefined &&
    ((prije !== undefined && promjena(sada, prije) !== null) || (lani !== undefined && promjena(sada, lani) !== null));
  return (
    <div className="min-w-0 rounded-card bg-white p-4 shadow-card sm:p-5 print:border print:border-line print:shadow-none">
      <p className="text-xs font-medium text-muted sm:text-sm">{label}</p>
      <p className="mt-1.5 break-words font-display text-xl font-bold tabular-nums sm:mt-2 sm:text-2xl">{vrijednost}</p>
      {imaPoredjenje && sada !== undefined ? (
        <div className="mt-1 flex flex-col">
          <Promjena sada={sada} prije={prije} tekst={prijeTekst} obrnuto={obrnuto} />
          <Promjena sada={sada} prije={lani} tekst={laniTekst} obrnuto={obrnuto} />
        </div>
      ) : (
        hint && <p className="mt-1 text-xs text-muted">{hint}</p>
      )}
    </div>
  );
}
