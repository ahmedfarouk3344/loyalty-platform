"use client";

import { useEffect, useState } from "react";
import { Alert, Card, PageHeader, Spinner, Stat, Table } from "@/components/ui";
import { apiGet, ApiError } from "@/lib/api";
import { useLocale } from "@/lib/i18n";
import type { Customer, LoyaltyProgram } from "@/lib/types";

export default function OverviewPage() {
  const { t } = useLocale();

  const [customers, setCustomers] = useState<Customer[]>([]);
  const [programs, setPrograms] = useState<LoyaltyProgram[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    async function load() {
      try {
        const [customerList, programList] = await Promise.all([
          apiGet<Customer[]>("/api/customers"),
          apiGet<LoyaltyProgram[]>("/api/loyalty-programs"),
        ]);
        setCustomers(customerList);
        setPrograms(programList);
      } catch (caught) {
        setError(caught instanceof ApiError ? caught.message : t.error);
      } finally {
        setLoading(false);
      }
    }

    void load();
  }, [t.error]);

  if (loading) return <Spinner label={t.loading} />;
  if (error) return <Alert>{error}</Alert>;

  const cards = customers.flatMap((customer) => customer.cards);
  const stamps = cards.reduce((total, card) => total + card.stampsBalance, 0);
  const points = cards.reduce((total, card) => total + card.pointsBalance, 0);

  return (
    <>
      <PageHeader title={t.overview} subtitle={programs[0]?.name} />

      <div className="grid gap-3 sm:grid-cols-4">
        <Stat label={t.totalCustomers} value={customers.length} />
        <Stat label={t.activeCards} value={cards.filter((card) => card.status === "Active").length} />
        <Stat label={t.stampsIssued} value={stamps} />
        <Stat label={t.pointsIssued} value={points} />
      </div>

      <div className="mt-8">
        <h2 className="mb-3 text-sm font-semibold text-slate-800">{t.customers}</h2>

        {customers.length === 0 ? (
          <Card>
            <p className="text-sm text-slate-500">{t.empty}</p>
          </Card>
        ) : (
          <Table head={[t.fullName, t.phone, t.card, t.stamps, t.points, t.status]}>
            {customers.slice(0, 10).map((customer) => (
              <tr key={customer.id}>
                <td className="px-4 py-3 font-medium text-slate-900">{customer.fullName}</td>
                <td className="px-4 py-3 font-mono text-xs text-slate-600" dir="ltr">{customer.phone}</td>
                <td className="px-4 py-3 font-mono text-xs text-slate-600">
                  {customer.cards[0]?.cardNumber ?? "—"}
                </td>
                <td className="px-4 py-3">{customer.cards[0]?.stampsBalance ?? 0}</td>
                <td className="px-4 py-3">{customer.cards[0]?.pointsBalance ?? 0}</td>
                <td className="px-4 py-3 text-slate-600">{customer.isActive ? t.active : t.inactive}</td>
              </tr>
            ))}
          </Table>
        )}
      </div>
    </>
  );
}
