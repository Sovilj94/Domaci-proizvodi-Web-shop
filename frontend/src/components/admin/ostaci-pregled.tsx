"use client";

import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/field";
import { useToast } from "@/components/ui/toast";
import { ApiRequestError } from "@/lib/api/client";
import { adminApi } from "@/lib/api/endpoints";
import type { OstatakPakerske, PakerskaLista } from "@/lib/api/contracts";
import { nepregledaniOstaci } from "@/lib/admin/nabavka";
import { cn } from "@/lib/utils";

const broj = (x: number) => Number(x.toFixed(3)).toLocaleString("sr-Latn");
const procitaj = (s: string): number | null => {
  const t = s.trim().replace(",", ".");
  if (!t) return null;
  const n = Number(t);
  return Number.isFinite(n) && n >= 0 ? n : null;
};

/**
 * Roba ostala poslije dostava prethodne sedmice, na vrhu nabavke: prije nego što ode dalje
 * treba je pregledati. „Uredno" je pušta u ovu sedmicu (umanjuje nabavku), „Otpiši" skida
 * neupotrebljiv dio — toliko se onda više kupuje, a otkupni listovi se označe za osvježavanje.
 */
export function OstaciPregled({ lista }: { lista: PakerskaLista }) {
  const ostaci = lista.ostaci ?? [];
  if (ostaci.length === 0) return null;
  const nepregledano = nepregledaniOstaci(ostaci).length;
  const sedmica = ostaci[0].sedmica;

  return (
    <section
      className={cn(
        "overflow-hidden rounded-card shadow-card print:shadow-none",
        nepregledano > 0 ? "bg-honey-100 ring-1 ring-honey-300" : "bg-white",
      )}
    >
      <header className="flex flex-wrap items-center gap-2 border-b border-line px-3 py-2">
        {nepregledano > 0 ? (
          <AlertTriangle className="h-4 w-4 text-honey-700" />
        ) : (
          <CheckCircle2 className="h-4 w-4 text-brand-600" />
        )}
        <h2 className="font-display text-lg font-bold text-ink">Ostalo od sedmice {sedmica}.</h2>
        <p className="w-full text-sm text-muted sm:w-auto">
          {nepregledano > 0
            ? "Provjeri da li je roba uredna za dalju distribuciju ili je za otpis. Uredna umanjuje nabavku."
            : "Sve pregledano — upotrebljiv ostatak je već oduzet od nabavke."}
        </p>
      </header>
      <ul className="divide-y divide-line">
        {ostaci.map((o) => (
          <RedOstatka key={o.id} o={o} />
        ))}
      </ul>
    </section>
  );
}

function RedOstatka({ o }: { o: OstatakPakerske }) {
  const qc = useQueryClient();
  const { show } = useToast();
  const [otpis, setOtpis] = useState<string | null>(null);

  const pregled = useMutation({
    mutationFn: (otpisano: number) => adminApi.pregledajOstatak(o.id, otpisano),
    onSuccess: (_, otpisano) => {
      // Mijenja nabavku (pakerska lista) i otkupne listove te sedmice.
      qc.invalidateQueries({ queryKey: ["admin", "korpice", "pakerska"] });
      qc.invalidateQueries({ queryKey: ["admin", "otkupni-listovi"] });
      qc.invalidateQueries({ queryKey: ["admin", "zadaci"] });
      qc.invalidateQueries({ queryKey: ["admin", "ostatak-robe"] });
      show(otpisano > 0 ? `Otpisano ${broj(otpisano)} ${o.jedinica}` : "Označeno kao uredno");
      setOtpis(null);
    },
    onError: (e) => show(e instanceof ApiRequestError ? e.message : "Čuvanje nije uspjelo", "error"),
  });

  const unesenOtpis = otpis === null ? null : procitaj(otpis);
  const status =
    o.provjerenoAt == null
      ? { tekst: "Nije pregledano", klasa: "bg-honey-100 text-honey-700" }
      : o.otpisano > 0
        ? { tekst: `Otpisano ${broj(o.otpisano)} ${o.jedinica}`, klasa: "bg-red-50 text-red-700" }
        : { tekst: "Uredno", klasa: "bg-brand-100 text-brand-700" };

  return (
    <li className="flex flex-wrap items-center gap-x-4 gap-y-2 px-3 py-2.5 text-sm">
      <div className="min-w-[10rem] flex-1">
        <p className="font-medium text-ink">
          {o.artikal}{" "}
          <span className="tabular-nums text-muted">
            · ostalo {broj(o.kolicina)} {o.jedinica}
          </span>
        </p>
        <p className="text-xs text-muted">
          {o.uNarudzbama > 0
            ? `${broj(o.uNarudzbama)} ${o.jedinica} ide u narudžbe ove sedmice umjesto nove nabavke`
            : o.upotrebljivo > 0
              ? "Ove sedmice nema narudžbi za ovaj artikal"
              : "Sve otpisano — kupuje se puna količina"}
        </p>
      </div>
      <span className={cn("rounded-full px-2 py-0.5 text-xs font-semibold", status.klasa)}>{status.tekst}</span>
      {otpis === null ? (
        <div className="flex gap-2 print:hidden">
          <Button size="sm" variant="secondary" onClick={() => pregled.mutate(0)} disabled={pregled.isPending}>
            Uredno
          </Button>
          <Button size="sm" variant="secondary" onClick={() => setOtpis(String(o.otpisano || o.kolicina))}>
            Otpiši
          </Button>
        </div>
      ) : (
        <form
          className="flex items-center gap-2 print:hidden"
          onSubmit={(e) => {
            e.preventDefault();
            if (unesenOtpis !== null) pregled.mutate(unesenOtpis);
          }}
        >
          <Input
            value={otpis}
            onChange={(e) => setOtpis(e.target.value)}
            inputMode="decimal"
            aria-label={`Koliko ${o.jedinica} otpisati`}
            className="w-20"
          />
          <span className="text-muted">{o.jedinica}</span>
          <Button
            size="sm"
            variant="danger"
            type="submit"
            disabled={pregled.isPending || unesenOtpis === null || unesenOtpis > o.kolicina}
          >
            Otpiši
          </Button>
          <Button size="sm" variant="secondary" type="button" onClick={() => setOtpis(null)}>
            Odustani
          </Button>
        </form>
      )}
    </li>
  );
}
