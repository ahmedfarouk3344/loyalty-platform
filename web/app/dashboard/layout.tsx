"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect } from "react";
import { LocaleSwitcher } from "@/components/LocaleSwitcher";
import { tokens } from "@/lib/api";
import { useLocale } from "@/lib/i18n";

export default function DashboardLayout({ children }: { children: React.ReactNode }) {
  const { t } = useLocale();
  const router = useRouter();
  const pathname = usePathname();
  useEffect(() => {
    if (!tokens.access) router.replace("/login");
  }, [router]);

  const nav = [
    { href: "/dashboard", label: t.overview },
    { href: "/dashboard/customers", label: t.customers },
    { href: "/dashboard/business", label: t.business },
    { href: "/staff/scan", label: t.scanner },
    { href: "/admin", label: t.admin },
  ];

  return (
    <div className="min-h-screen">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-5xl flex-wrap items-center justify-between gap-3 px-5 py-3">
          <span className="text-sm font-bold text-teal-700">Loyalty Platform</span>

          <nav className="flex flex-wrap items-center gap-1">
            {nav.map((item) => {
              const active = pathname === item.href;
              return (
                <Link
                  key={item.href}
                  href={item.href}
                  className={`rounded-lg px-3 py-1.5 text-sm font-medium ${
                    active ? "bg-teal-50 text-teal-800" : "text-slate-600 hover:bg-slate-100"
                  }`}
                >
                  {item.label}
                </Link>
              );
            })}
          </nav>

          <div className="flex items-center gap-2">
            <LocaleSwitcher />
            <button
              type="button"
              onClick={() => {
                tokens.clear();
                router.push("/login");
              }}
              className="rounded-lg px-3 py-1.5 text-xs font-semibold text-slate-600 hover:bg-slate-100"
            >
              {t.signOut}
            </button>
          </div>
        </div>
      </header>

      <main className="mx-auto max-w-5xl px-5 py-8">{children}</main>
    </div>
  );
}
