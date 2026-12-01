"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle } from "lucide-react";
import { Button } from "@/components/ui/button";
import { EmptyState } from "@/components/ui/empty-state";
import { Input } from "@/components/ui/field";
import { LoadingBlock } from "@/components/ui/spinner";
import { useToast } from "@/components/ui/toast";
import { ApiRequestError } from "@/lib/api/client";
import { adminApi } from "@/lib/api/endpoints";
import type { UnosOstatka } from "@/lib/api/contracts";
import { formatDateTime } from "@/lib/utils";

const broj = (x: number) => Number(x.toFixed(3)).toLocaleString("sr-Latn");
/** Prazno = nije upisano (null); „2,5" i „2.5" su isti broj; pogrešno = undefined. */
const procitaj = (s: string): number | null | undefined => {
  const t = s.trim().replace(",", ".");
  if (!t) return null;
  const n = Number(t);
  return Number.isFinite(n) && n >= 0 ? n : undefined;
};

/**
 * Upis ostatka kad se sve razveze: po artiklu iz nabavke te sedmice koliko je ostalo. Predlog je
 * primljeno (otkupni listovi) + ostatak od ranije − isporučeno; prazno polje znači „nije upisano",
 * 0 znači „ništa nije ostalo". Ostatak se sljedeće sedmice pregleda i umanjuje njenu nabavku.
 */
export function UnosOstatkaRobe({ godina, sedmica }: { godina: number; sedmica: number }) {
  const kljuc = ["admin", "ostatak-robe", godina, sedmica] as const;
  const q = useQuery({ queryKey: kljuc, queryFn: () => adminApi.ostatakRobe(godina, sedmica) });

  if (q.isLoading) return <LoadingBlock />;
  if (q.isError || !q.data)
    return (
      <EmptyState
        title="Ne mogu da učitam ostatak"
        description="Provjeri konekciju pa pokušaj ponovo."
        action={<Button onClick={() => q.refetch()}>Pokušaj ponovo</Button>}
      />
    );
  // Ključ po vremenu upisa: poslije čuvanja forma kreće od sačuvanog.
  return <Forma key={q.data.upisanoAt ?? "prazno"} d={q.data} kljuc={kljuc} />;
}

function Forma({ d, kljuc }: { d: UnosOstatka; kljuc: readonly unknown[] }) {
  const qc = useQueryClient();
  const { show } = useToast();
  const [vrijednosti, setVrijednosti] = useState<Record<string, string>>(() =>
    Object.fromEntries(d.stavke.map((s) => [s.productId, s.ostalo != null ? String(s.ostalo) : ""])),
  );
  const procitano = d.stavke.map((s) => ({ s, v: procitaj(vrijednosti[s.productId] ?? "") }));
  const greska = procitano.some((x) => x.v === undefined);

  const sacuvaj = useMutation({
    mutationFn: () =>
      adminApi.sacuvajOstatak(
        d.godina,
        d.sedmica,
        procitano.map(({ s, v }) => ({ productId: s.productId, kolicina: v ?? null })),
      ),
    onSuccess: (novo) => {
      qc.setQueryData(kljuc, novo);
      // Ostatak mijenja nabavku sljedeće sedmice.
      qc.invalidateQueries({ queryKey: ["admin", "korpice", "pakerska"] });
      qc.invalidateQueries({ queryKey: ["admin", "otkupni-listovi"] });
      qc.invalidateQueries({ queryKey: ["admin", "zadaci"] });
      show("Ostatak je sačuvan");
    },
    onError: (e) => show(e instanceof ApiRequestError ? e.message : "Čuvanje nije uspjelo", "error"),
  });

  if (d.stavke.length === 0)
    return <EmptyState title="Nema robe za ovu sedmicu" description="Nabavka ove sedmice je prazna, pa nema ni ostatka." />;

  const popuniPredlogom = () =>
    setVrijednosti((v) =>
      Object.fromEntries(
        d.stavke.map((s) => [s.productId, v[s.productId]?.trim() ? v[s.productId] : s.predlog != null ? String(s.predlog) : ""]),
      ),
    );

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault();
        if (!greska) sacuvaj.mutate();
      }}
      className="space-y-4"
    >
      <div className="rounded-card bg-white px-4 py-3 text-sm shadow-card">
        <p className="text-ink">
          Kad se sve razveze, upiši koliko je čega ostalo. Ostatak se pregleda u nabavci sedmice {d.sljedecaSedmica}.
          — uredan umanjuje šta se kupuje, a neuredan se otpiše.
        </p>
        {d.upisanoAt && <p className="mt-1 text-xs text-muted">Zadnji upis: {formatDateTime(d.upisanoAt)}</p>}
      </div>

      {d.neisporuceno > 0 && (
        <p className="flex items-center gap-2 rounded-card bg-honey-100 px-4 py-3 text-sm font-medium text-honey-700">
          <AlertTriangle className="h-4 w-4 shrink-0" />
          Još {d.neisporuceno} {d.neisporuceno === 1 ? "narudžba nije razvezena" : "narudžbi nije razvezeno"} — ostatak upiši
          kad se sve razveze.
        </p>
      )}

      <div className="overflow-x-auto rounded-card bg-white shadow-card">
        <table className="w-full text-sm sm:min-w-[40rem]">
          <thead className="text-left text-xs text-muted">
            <tr className="border-b border-line">
              <th className="px-3 py-2.5 font-medium">Artikal</th>
              <th className="px-3 py-2.5 text-right font-medium">Isporučeno</th>
              <th className="px-3 py-2.5 text-right font-medium">Primljeno</th>
              <th className="px-3 py-2.5 text-right font-medium" title="Upotrebljiv ostatak prethodne sedmice">
                Od ranije
              </th>
              <th className="px-3 py-2.5 text-right font-medium">Predlog</th>
              <th className="px-3 py-2.5 text-right font-medium">Ostalo</th>
            </tr>
          </thead>
          <tbody className="tabular-nums">
            {procitano.map(({ s, v }) => (
              <tr key={s.productId} className="border-b border-line last:border-0">
                <td className="px-3 py-2 font-medium text-ink">
                  {s.artikal}
                  {s.provjerenoAt && (
                    <span className="block text-xs font-normal text-muted">
                      Pregledano{s.otpisano > 0 ? ` — otpisano ${broj(s.otpisano)} ${s.jedinica}` : " — uredno"}
                    </span>
                  )}
                </td>
                <td className="whitespace-nowrap px-3 py-2 text-right">
                  {broj(s.isporuceno)} {s.jedinica}
                </td>
                <td className="whitespace-nowrap px-3 py-2 text-right text-muted">
                  {s.primljeno != null ? `${broj(s.primljeno)} ${s.jedinica}` : "—"}
                </td>
                <td className="whitespace-nowrap px-3 py-2 text-right text-muted">
                  {s.odRanije > 0 ? `${broj(s.odRanije)} ${s.jedinica}` : "—"}
                </td>
                <td className="whitespace-nowrap px-3 py-2 text-right text-muted">
                  {s.predlog != null ? `${broj(s.predlog)} ${s.jedinica}` : "—"}
                </td>
                <td className="px-3 py-1.5 text-right">
                  <div className="flex items-center justify-end gap-1.5">
                    <Input
                      value={vrijednosti[s.productId] ?? ""}
                      onChange={(e) => setVrijednosti((x) => ({ ...x, [s.productId]: e.target.value }))}
                      inputMode="decimal"
                      placeholder={s.predlog != null ? broj(s.predlog) : ""}
                      aria-label={`Ostalo: ${s.artikal}`}
                      aria-invalid={v === undefined || undefined}
                      className="w-24 text-right"
                    />
                    <span className="w-8 text-left text-muted">{s.jedinica}</span>
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {greska && <p className="text-sm text-red-600">Ostatak mora biti broj, 0 ili veći.</p>}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={greska || sacuvaj.isPending}>
          {sacuvaj.isPending ? "Čuvam…" : "Sačuvaj ostatak"}
        </Button>
        {d.stavke.some((s) => s.predlog != null) && (
          <Button type="button" variant="secondary" onClick={popuniPredlogom}>
            Popuni prazna polja predlogom
          </Button>
        )}
      </div>
      <p className="text-xs text-muted">Prazno polje = nije upisano. Upiši 0 ako ništa nije ostalo.</p>
    </form>
  );
}
