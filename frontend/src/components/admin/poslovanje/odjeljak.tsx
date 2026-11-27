"use client";

import { useEffect, useRef } from "react";

/**
 * Sklopivi odjeljak analitike. Pri štampi se otvara (`beforeprint`) — zatvoren `<details>` bi na
 * papiru ostao samo naslov — a poslije štampe se vraća kako je bio.
 */
export function Odjeljak({
  naslov,
  opis,
  children,
  otvoren = true,
}: {
  naslov: string;
  opis?: string;
  children: React.ReactNode;
  otvoren?: boolean;
}) {
  const ref = useRef<HTMLDetailsElement>(null);
  useEffect(() => {
    let bio = true;
    const prije = () => {
      if (!ref.current) return;
      bio = ref.current.open;
      ref.current.open = true;
    };
    const poslije = () => {
      if (ref.current) ref.current.open = bio;
    };
    window.addEventListener("beforeprint", prije);
    window.addEventListener("afterprint", poslije);
    return () => {
      window.removeEventListener("beforeprint", prije);
      window.removeEventListener("afterprint", poslije);
    };
  }, []);

  return (
    <details ref={ref} open={otvoren} className="group rounded-card bg-white shadow-card print:shadow-none">
      <summary className="flex cursor-pointer list-none items-baseline justify-between gap-3 px-4 py-4 sm:px-5">
        <h2 className="font-display text-lg font-bold text-ink">{naslov}</h2>
        <span className="text-muted transition-transform group-open:rotate-90 print:hidden">›</span>
      </summary>
      <div className="space-y-4 border-t border-line px-3 py-4 sm:px-5">
        {opis && <p className="text-sm text-muted">{opis}</p>}
        {children}
      </div>
    </details>
  );
}
