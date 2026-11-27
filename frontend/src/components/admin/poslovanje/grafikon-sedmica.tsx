import Link from "next/link";
import { skalaGrafikona } from "@/lib/admin/poslovanje";
import type { SedmicaPoslovanja } from "@/lib/api/contracts";

const V = 200;
const L = 48;
const SIRINA = 720;
const km = (x: number) => Math.round(x).toLocaleString("sr-Latn");

/** Neto (svijetlo) i zarada na robi (tamno) po sedmici; klik na stub otvara nabavku te sedmice. */
export function GrafikonSedmica({ sedmice }: { sedmice: SedmicaPoslovanja[] }) {
  const { max, podjele } = skalaGrafikona(sedmice.flatMap((s) => [s.neto, s.zarada]));
  const korak = (SIRINA - L) / Math.max(1, sedmice.length);
  const y = (x: number) => V - (Math.max(0, x) / max) * V;
  return (
    <figure className="space-y-2">
      <svg viewBox={`0 -12 ${SIRINA} ${V + 36}`} className="w-full" role="img" aria-label="Neto prihod i zarada po sedmicama">
        {podjele.map((p) => (
          <g key={p}>
            <line x1={L} x2={SIRINA} y1={y(p)} y2={y(p)} className={p === 0 ? "stroke-muted" : "stroke-line"} strokeWidth={1} />
            <text x={L - 6} y={y(p) + 4} textAnchor="end" className="fill-muted text-[10px]">
              {p.toLocaleString("sr-Latn")}
            </text>
          </g>
        ))}
        {sedmice.map((s, i) => {
          const x = L + i * korak + korak * 0.18;
          const sir = korak * 0.3;
          return (
            <Link key={`${s.godina}-${s.sedmica}`} href={`/admin/nabavka?datum=${s.isporuka.slice(0, 10)}`}>
              <g className={s.uToku ? "cursor-pointer opacity-45 hover:opacity-70" : "cursor-pointer hover:opacity-80"}>
                <title>{`Sedmica ${s.sedmica}: neto ${km(s.neto)} KM, zarada ${km(s.zarada)} KM, ${s.narudzbi} narudžbi${s.uToku ? " (u toku)" : ""}`}</title>
                <rect x={L + i * korak} y={-12} width={korak} height={V + 36} className="fill-transparent" />
                <rect x={x} y={y(s.neto)} width={sir} height={V - y(s.neto)} rx={2} className="fill-brand-200" />
                <rect x={x + sir + 1} y={y(s.zarada)} width={sir} height={V - y(s.zarada)} rx={2} className="fill-brand-700" />
                <text x={x + sir} y={V + 16} textAnchor="middle" className="fill-muted text-[10px]">
                  {s.sedmica}
                </text>
              </g>
            </Link>
          );
        })}
      </svg>
      <figcaption className="flex flex-wrap gap-4 text-xs text-muted">
        <span>
          <span className="mr-1 inline-block h-2.5 w-2.5 rounded-sm bg-brand-200" />
          Neto prihod (KM)
        </span>
        <span>
          <span className="mr-1 inline-block h-2.5 w-2.5 rounded-sm bg-brand-700" />
          Zarada na robi (KM)
        </span>
        <span>Broj ispod stuba je sedmica (blijeda = u toku); klik otvara njenu nabavku.</span>
      </figcaption>
    </figure>
  );
}
