"use client";

import { useEffect, useState } from "react";
import { Alert, Card, Input, PageHeader, Spinner, Table } from "@/components/ui";
import { apiGet, ApiError } from "@/lib/api";
import { useLocale } from "@/lib/i18n";
import type { Customer, LedgerEntry } from "@/lib/types";

export default function CustomersPage() {
  const { t } = useLocale();

  const [customers, setCustomers] = useState<Customer[]>([]);
  const [search, setSearch] = useState("");
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [selected, setSelected] = useState<Customer | null>(null);
  const [ledger, setLedger] = useState<LedgerEntry[]>([]);
  const [ledgerLoading, setLedgerLoading] = useState(false);

  useEffect(() => {
    let cancelled = false;

    async function load() {
      setLoading(true);
      try {
        const query = search.trim() ? `?search=${encodeURIComponent(search.trim())}` : "";
        const list = await apiGet<Customer[]>(`/api/customers${query}`);
        if (!cancelled) setCustomers(list);
      } catch (caught) {
        if (!cancelled) setError(caught instanceof ApiError ? caught.message : t.error);
      } finally {
        if (!cancelled) setLoading(false);
      }
    }

    const timer = window.setTimeout(load, 250);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [search, t.error]);

  async function openLedger(customer: Customer) {
    setSelected(customer);
    setLedgerLoading(true);
    setLedger([]);

    try {
      setLedger(await apiGet<LedgerEntry[]>(`/api/customers/${customer.id}/ledger`));
    } catch {
      setLedger([]);
    } finally {
      setLedgerLoading(false);
    }
  }

  return (
    <>
      <PageHeader
        title={t.customers}
        action={
          <div className="w-64">
            <Input
              placeholder={t.fullName}
              value={search}
              onChange={(event) => setSearch(event.target.value)}
            />
          </div>
        }
      />

      {error ? <Alert>{error}</Alert> : null}
      {loading ? <Spinner label={t.loading} /> : null}

      {!loading && customers.length === 0 ? (
        <Card>
          <p className="text-sm text-slate-500">{t.empty}</p>
        </Card>
      ) : null}

      {!loading && customers.length > 0 ? (
        <Table head={[t.fullName, t.phone, t.card, t.stamps, t.points, t.visits, t.actions]}>
          {customers.map((customer) => {
            const card = customer.cards[0];
            return (
              <tr key={customer.id}>
                <td className="px-4 py-3 font-medium text-slate-900">{customer.fullName}</td>
                <td className="px-4 py-3 font-mono text-xs text-slate-600" dir="ltr">{customer.phone}</td>
                <td className="px-4 py-3 font-mono text-xs text-slate-600" dir="ltr">{card?.cardNumber ?? "—"}</td>
                <td className="px-4 py-3">{card?.stampsBalance ?? 0}</td>
                <td className="px-4 py-3">{card?.pointsBalance ?? 0}</td>
                <td className="px-4 py-3">{card?.visitsCount ?? 0}</td>
                <td className="px-4 py-3">
                  <button
                    type="button"
                    onClick={() => void openLedger(customer)}
                    className="text-sm font-semibold text-teal-700 hover:underline"
                  >
                    {t.ledger}
                  </button>
                </td>
              </tr>
            );
          })}
        </Table>
      ) : null}

      {selected ? (
        <div className="mt-8">
          <h2 className="mb-3 text-sm font-semibold text-slate-800">
            {t.ledger} · {selected.fullName}
          </h2>

          {ledgerLoading ? <Spinner label={t.loading} /> : null}

          {!ledgerLoading && ledger.length === 0 ? (
            <Card>
              <p className="text-sm text-slate-500">{t.empty}</p>
            </Card>
          ) : null}

          {!ledgerLoading && ledger.length > 0 ? (
            <Table head={[t.type, t.stamps, t.points, t.balance, t.createdAt]}>
              {ledger.map((entry) => (
                <tr key={entry.id}>
                  <td className="px-4 py-3 font-medium text-slate-800">{entry.type}</td>
                  <td className="px-4 py-3">{entry.stampsDelta}</td>
                  <td className="px-4 py-3">{entry.pointsDelta}</td>
                  <td className="px-4 py-3 text-slate-600">
                    {entry.stampsBalanceAfter} / {entry.pointsBalanceAfter}
                  </td>
                  <td className="px-4 py-3 text-xs text-slate-500" dir="ltr">
                    {new Date(entry.occurredAt).toLocaleString()}
                  </td>
                </tr>
              ))}
            </Table>
          ) : null}
        </div>
      ) : null}
    </>
  );
}
