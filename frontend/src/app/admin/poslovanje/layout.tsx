import { Suspense } from "react";
import { PoslovanjeTabovi } from "@/components/admin/poslovanje/tabovi";

/** Zajednički okvir Poslovanja: kartice iznad svakog ekrana (Sedmice, Mjeseci, Godina, Troškovi, Plan). */
export default function PoslovanjeLayout({ children }: { children: React.ReactNode }) {
  return (
    <div className="space-y-5">
      <Suspense fallback={<div className="h-10" />}>
        <PoslovanjeTabovi />
      </Suspense>
      {children}
    </div>
  );
}
