"use client";

import Link from "next/link";
import { LocaleSwitcher } from "@/components/LocaleSwitcher";
import { useLocale } from "@/lib/i18n";

export default function Home() {
  const { t } = useLocale();

  const links = [
    { href: "/dashboard", label: t.dashboard },
    { href: "/staff/scan", label: t.scanner },
    { href: "/login", label: t.signIn },
  ];

  return (
    <main className="mx-auto flex min-h-screen max-w-3xl flex-col justify-center gap-8 px-6 py-16">
      <div className="flex items-start justify-between gap-4">
        <div>
          <p className="text-sm font-semibold tracking-wide text-teal-700 uppercase">Loyalty Platform</p>
          <h1 className="mt-3 text-4xl font-bold text-slate-900">{t.brandTagline}</h1>
        </div>
        <LocaleSwitcher />
      </div>

      <div className="grid gap-3 sm:grid-cols-3">
        {links.map((link) => (
          <Link
            key={link.href}
            href={link.href}
            className="rounded-2xl border border-slate-200 bg-white px-5 py-6 text-sm font-semibold text-slate-800 shadow-sm transition hover:border-teal-600 hover:text-teal-800"
          >
            {link.label}
          </Link>
        ))}
      </div>
    </main>
  );
}
