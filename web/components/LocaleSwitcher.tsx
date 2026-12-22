"use client";

import { useLocale } from "@/lib/i18n";

export function LocaleSwitcher({ className = "" }: { className?: string }) {
  const { t, toggle } = useLocale();

  return (
    <button
      type="button"
      onClick={toggle}
      className={`rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-700 hover:bg-slate-50 ${className}`}
    >
      {t.language}
    </button>
  );
}
