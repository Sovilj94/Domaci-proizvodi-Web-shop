"use client";

import Link from "next/link";
import { usePathname, useSearchParams } from "next/navigation";
import { tabovi } from "@/lib/admin/poslovanje";
import { cn } from "@/lib/utils";

/** Kartice Poslovanja: Sedmice · Mjeseci · Godina · Troškovi · Plan; izabrani period ide uz link. */
export function PoslovanjeTabovi() {
  const pathname = usePathname();
  const params = useSearchParams();
  const godina = Number(params.get("godina")) || undefined;
  const mjesec = Number(params.get("mjesec")) || undefined;
  return (
    <nav aria-label="Poslovanje" className="-mx-1 overflow-x-auto print:hidden">
      <ul className="flex min-w-max gap-1 rounded-full bg-sand p-1">
        {tabovi(godina, mjesec).map((t) => {
          const aktivan = pathname === t.href.split("?")[0];
          return (
            <li key={t.naziv}>
              <Link
                href={t.href}
                aria-current={aktivan ? "page" : undefined}
                className={cn(
                  "block rounded-full px-4 py-1.5 text-sm font-semibold transition-colors",
                  aktivan ? "bg-white text-ink shadow-card" : "text-muted hover:text-ink",
                )}
              >
                {t.naziv}
              </Link>
            </li>
          );
        })}
      </ul>
    </nav>
  );
}
