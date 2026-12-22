"use client";

import { useEffect, useState } from "react";
import { LocaleSwitcher } from "@/components/LocaleSwitcher";
import { Alert, Card, PageHeader, Spinner, Table } from "@/components/ui";
import { apiGet, ApiError } from "@/lib/api";
import { useLocale } from "@/lib/i18n";

type TenantRow = {
  id: string;
  name: string;
  slug: string;
  status: string;
  planCode: string;
  customers: number;
  createdAt: string;
};

export default function AdminPage() {
  const { t } = useLocale();

  const [tenants, setTenants] = useState<TenantRow[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    apiGet<TenantRow[]>("/api/admin/tenants")
      .then(setTenants)
      .catch((caught) =>
        setError(
          caught instanceof ApiError && caught.status === 403 ? t.notAuthorized : t.error,
        ),
      )
      .finally(() => setLoading(false));
  }, [t.error, t.notAuthorized]);

  return (
    <div className="min-h-screen">
      <header className="border-b border-slate-200 bg-white">
        <div className="mx-auto flex max-w-5xl items-center justify-between px-5 py-3">
          <span className="text-sm font-bold text-teal-700">{t.admin}</span>
          <LocaleSwitcher />
        </div>
      </header>

      <main className="mx-auto max-w-5xl px-5 py-8">
        <PageHeader title={t.tenants} />

        {loading ? <Spinner label={t.loading} /> : null}
        {error ? <Alert>{error}</Alert> : null}

        {!loading && !error && tenants.length === 0 ? (
          <Card>
            <p className="text-sm text-slate-500">{t.empty}</p>
          </Card>
        ) : null}

        {!loading && tenants.length > 0 ? (
          <Table head={[t.tenant, t.plan, t.customers, t.status, t.createdAt]}>
            {tenants.map((tenant) => (
              <tr key={tenant.id}>
                <td className="px-4 py-3">
                  <div className="font-medium text-slate-900">{tenant.name}</div>
                  <div className="font-mono text-xs text-slate-500">/{tenant.slug}</div>
                </td>
                <td className="px-4 py-3 text-slate-600">{tenant.planCode}</td>
                <td className="px-4 py-3">{tenant.customers}</td>
                <td className="px-4 py-3 text-slate-600">{tenant.status}</td>
                <td className="px-4 py-3 text-xs text-slate-500" dir="ltr">
                  {new Date(tenant.createdAt).toLocaleDateString()}
                </td>
              </tr>
            ))}
          </Table>
        ) : null}
      </main>
    </div>
  );
}
