"use client";

import Link from "next/link";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { EmptyState } from "@/components/ui/empty-state";
import { LoadingBlock } from "@/components/ui/spinner";
import { GrafikonSedmica } from "@/components/admin/poslovanje/grafikon-sedmica";
import { KarticaPoslovanja, Promjena } from "@/components/admin/poslovanje/kartica-poslovanja";
import { Odjeljak } from "@/components/admin/poslovanje/odjeljak";
import { Tabela } from "@/components/admin/poslovanje/tabela";
import { adminApi } from "@/lib/api/endpoints";
import type { SedmicaPoslovanja } from "@/lib/api/contracts";
import { formatDate, formatPrice } from "@/lib/utils";

/** Vrijednost u tabeli sa ▲/▼ prema sedmici prije. */
function SaPromjenom({ tekst, sada, prije }: { tekst: string; sada: number; prije?: number }) {
  return (
    <span className="inline-flex flex-col items-end leading-tight">
      <span>{tekst}</span>
      <Promjena sada={sada} prije={prije} className="text-[11px]" />
    </span>
  );
}

const PRIJE = "od sedmice prije";

/**
 * Zadnjih 12 sedmica isporuke: prihod samo od isporučenih narudžbi, kao na mjesecu. Sedmica čija isporuka
 * još nije počela nije u nizu (bira server). Strelice porede sa sedmicom prije.
 */
export default function PoslovanjeSedmicePage() {
  const q = useQuery({ queryKey: ["admin", "poslovanje", "sedmice"], queryFn: () => adminApi.poslovanjeSedmice(12) });
  const d = q.data;
  // Kartice porede ZAVRŠENE sedmice: pola sedmice u toku prema cijeloj bi pokazalo lažan pad.
  const zavrsene = d?.sedmice.filter((s) => !s.uToku) ?? [];
  const zadnja = zavrsene.at(-1);
  const prije = zavrsene.at(-2);
  const uToku = d?.sedmice.find((s) => s.uToku);
  // Najnovija prva; svaka se poredi sa onom prije sebe — najstarija nema s čim, pa je bez strelice.
  const redovi: { s: SedmicaPoslovanja; p?: SedmicaPoslovanja }[] = d
    ? d.sedmice.map((s, i) => ({ s, p: i > 0 && !s.uToku ? d.sedmice[i - 1] : undefined })).reverse()
    : [];

  return (
    <div className="space-y-6">
      <div>
        <h1 className="font-display text-2xl font-bold">Poslovanje — zadnjih 12 sedmica</h1>
        <p className="text-muted">
          Sedmica po danu isporuke; prihod samo od isporučenih narudžbi.
          {uToku && ` Sedmica ${uToku.sedmica} je u toku — njeni brojevi još rastu i ne porede se.`}
        </p>
      </div>

      {q.isLoading ? (
        <LoadingBlock />
      ) : q.isError || !d || !zadnja ? (
        <EmptyState
          title="Ne mogu da učitam sedmice"
          description="Provjeri konekciju pa pokušaj ponovo."
          action={<Button onClick={() => q.refetch()}>Pokušaj ponovo</Button>}
        />
      ) : (
        <>
          <div className="grid grid-cols-2 gap-3 sm:gap-4 lg:grid-cols-4">
            <KarticaPoslovanja
              label={`Neto prihod · sedmica ${zadnja.sedmica}`}
              vrijednost={formatPrice(zadnja.neto)}
              sada={zadnja.neto}
              prije={prije?.neto}
              prijeTekst={PRIJE}
            />
            <KarticaPoslovanja
              label="Zarada na robi"
              vrijednost={formatPrice(zadnja.zarada)}
              sada={zadnja.zarada}
              prije={prije?.zarada}
              prijeTekst={PRIJE}
            />
            <KarticaPoslovanja
              label="Narudžbe"
              vrijednost={String(zadnja.narudzbi)}
              sada={zadnja.narudzbi}
              prije={prije?.narudzbi}
              prijeTekst={PRIJE}
            />
            <KarticaPoslovanja
              label="Prosječna narudžba"
              vrijednost={formatPrice(zadnja.prosjecnaNarudzba)}
              sada={zadnja.prosjecnaNarudzba}
              prije={prije?.prosjecnaNarudzba}
              prijeTekst={PRIJE}
            />
          </div>

          <div className="rounded-card bg-white p-4 shadow-card sm:p-5 print:shadow-none">
            <GrafikonSedmica sedmice={d.sedmice} />
          </div>

          <Odjeljak naslov="Po sedmicama" opis="Strelica poredi sa sedmicom prije. Klik na sedmicu otvara njenu nabavku.">
            <Tabela
              kljuc={(r) => `${r.s.godina}-${r.s.sedmica}`}
              redovi={redovi}
              prazno="Nema sedmica."
              kolone={[
                {
                  naslov: "Sedmica",
                  vrijednost: ({ s }) => (
                    <Link className="underline-offset-2 hover:underline" href={`/admin/nabavka?datum=${s.isporuka.slice(0, 10)}`}>
                      {s.sedmica}/{s.godina}
                      {s.uToku && <span className="ml-1.5 rounded-full bg-honey-100 px-2 py-0.5 text-[11px] font-semibold text-honey-700">u toku</span>}
                      <span className="block text-xs text-muted">{formatDate(s.isporuka)}</span>
                    </Link>
                  ),
                },
                {
                  naslov: "Narudžbe",
                  vrijednost: ({ s, p }) => <SaPromjenom tekst={String(s.narudzbi)} sada={s.narudzbi} prije={p?.narudzbi} />,
                  desno: true,
                },
                {
                  naslov: "Korpice",
                  vrijednost: ({ s, p }) => <SaPromjenom tekst={String(s.korpica)} sada={s.korpica} prije={p?.korpica} />,
                  desno: true,
                },
                {
                  naslov: "Špajz",
                  vrijednost: ({ s, p }) => <SaPromjenom tekst={formatPrice(s.spajz)} sada={s.spajz} prije={p?.spajz} />,
                  desno: true,
                },
                {
                  naslov: "Neto",
                  vrijednost: ({ s, p }) => <SaPromjenom tekst={formatPrice(s.neto)} sada={s.neto} prije={p?.neto} />,
                  desno: true,
                },
                {
                  naslov: "Zarada",
                  vrijednost: ({ s, p }) => <SaPromjenom tekst={formatPrice(s.zarada)} sada={s.zarada} prije={p?.zarada} />,
                  desno: true,
                },
                {
                  naslov: "Prosjek",
                  vrijednost: ({ s, p }) => (
                    <SaPromjenom tekst={formatPrice(s.prosjecnaNarudzba)} sada={s.prosjecnaNarudzba} prije={p?.prosjecnaNarudzba} />
                  ),
                  desno: true,
                },
              ]}
            />
          </Odjeljak>
        </>
      )}
    </div>
  );
}
