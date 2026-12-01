"use client";

import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { RotateCcw, Trash2, X } from "lucide-react";
import { SmartImage } from "@/components/ui/smart-image";
import { useToast } from "@/components/ui/toast";
import { ApiRequestError } from "@/lib/api/client";
import { adminApi, type SlikaIstorije } from "@/lib/api/endpoints";
import { formatDate } from "@/lib/utils";

export const istorijaSlikaKljuc = (productId: string) => ["admin", "products", productId, "slike"] as const;

/**
 * „Ranije slike" ispod polja slike u formi proizvoda: zamijenjene i uklonjene slike tog polja.
 * „Vrati" je samo upiše u polje (snima se sa formom, a trenutna tada ide u istoriju); „Obriši"
 * je trajno briše, osim ako je još prikazuju stare narudžbe — to server odbije.
 */
export function IstorijaSlika({
  productId,
  vrsta,
  trenutna,
  onVrati,
}: {
  productId: string;
  vrsta: SlikaIstorije["vrsta"];
  trenutna: string;
  onVrati: (url: string) => void;
}) {
  const qc = useQueryClient();
  const { show } = useToast();
  const [potvrda, setPotvrda] = useState<string | null>(null);
  const { data } = useQuery({
    queryKey: istorijaSlikaKljuc(productId),
    queryFn: () => adminApi.istorijaSlika(productId),
  });

  const obrisi = useMutation({
    mutationFn: (kljuc: string) => adminApi.obrisiSlikuIzIstorije(productId, kljuc),
    onSuccess: () => {
      qc.invalidateQueries({ queryKey: istorijaSlikaKljuc(productId) });
      show("Slika obrisana");
    },
    onError: (err) => show(err instanceof ApiRequestError ? err.message : "Slika nije obrisana.", "error"),
    onSettled: () => setPotvrda(null),
  });

  // Slika upravo vraćena u polje (još nesnimljena) se ne nudi ponovo.
  const slike = (data ?? []).filter((s) => s.vrsta === vrsta && s.url !== trenutna);
  if (slike.length === 0) return null;

  return (
    <div className="mt-2">
      <p className="text-xs font-medium text-muted">Ranije slike</p>
      <ul className="mt-1 flex flex-wrap gap-2">
        {slike.map((s) => (
          <li key={s.kljuc} className="w-24">
            <div className="relative h-16 w-24 overflow-hidden rounded-lg bg-sand">
              <SmartImage src={s.url} alt="" sizes="96px" className={vrsta === "izrez" ? "object-contain" : undefined} />
            </div>
            <p className="mt-0.5 text-[11px] text-muted" title="Kad je slika zamijenjena ili uklonjena">
              do {formatDate(s.arhiviranaAt)}
            </p>
            <div className="flex items-center gap-1">
              {potvrda === s.kljuc ? (
                <>
                  <button
                    type="button"
                    onClick={() => obrisi.mutate(s.kljuc)}
                    disabled={obrisi.isPending}
                    className="rounded-md bg-red-600 px-1.5 py-0.5 text-[11px] font-medium text-white disabled:opacity-60"
                  >
                    Obriši trajno
                  </button>
                  <button
                    type="button"
                    onClick={() => setPotvrda(null)}
                    aria-label="Odustani"
                    className="grid h-6 w-6 place-items-center rounded-full text-muted hover:bg-sand"
                  >
                    <X className="h-3.5 w-3.5" />
                  </button>
                </>
              ) : (
                <>
                  <button
                    type="button"
                    onClick={() => onVrati(s.url)}
                    className="inline-flex items-center gap-0.5 rounded-md px-1 py-0.5 text-[11px] font-medium text-brand-700 hover:bg-brand-50"
                  >
                    <RotateCcw className="h-3 w-3" /> Vrati
                  </button>
                  <button
                    type="button"
                    onClick={() => setPotvrda(s.kljuc)}
                    aria-label="Obriši iz istorije"
                    title="Obriši iz istorije"
                    className="grid h-6 w-6 place-items-center rounded-full text-muted hover:bg-red-50 hover:text-red-600"
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                  </button>
                </>
              )}
            </div>
          </li>
        ))}
      </ul>
    </div>
  );
}
