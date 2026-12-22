"use client";

import { useEffect, useState } from "react";
import { Alert, Button, Card, Field, Input, PageHeader, Spinner } from "@/components/ui";
import { apiGet, apiPut, ApiError } from "@/lib/api";
import { useLocale } from "@/lib/i18n";
import type { Business, TenantSettings } from "@/lib/types";

export default function BusinessPage() {
  const { t } = useLocale();

  const [business, setBusiness] = useState<Business | null>(null);
  const [settings, setSettings] = useState<TenantSettings | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [saved, setSaved] = useState(false);

  useEffect(() => {
    async function load() {
      try {
        const [profile, tenantSettings] = await Promise.all([
          apiGet<Business>("/api/business"),
          apiGet<TenantSettings>("/api/business/settings"),
        ]);
        setBusiness(profile);
        setSettings(tenantSettings);
      } catch (caught) {
        setError(caught instanceof ApiError ? caught.message : t.error);
      } finally {
        setLoading(false);
      }
    }

    void load();
  }, [t.error]);

  async function save() {
    if (!business || !settings) return;

    setBusy(true);
    setError(null);
    setSaved(false);

    try {
      const updatedSettings = await apiPut<TenantSettings>("/api/business/settings", {
        brandName: settings.brandName,
        brandColorHex: settings.brandColorHex,
        accentColorHex: settings.accentColorHex,
        logoUrl: settings.logoUrl,
        walletLogoUrl: settings.walletLogoUrl,
        walletIconUrl: settings.walletIconUrl,
        supportEmail: settings.supportEmail,
        supportPhone: settings.supportPhone,
        qrTokenLifetimeSeconds: settings.qrTokenLifetimeSeconds,
        allowSelfEnrollment: settings.allowSelfEnrollment,
        pointsExpiryDays: settings.pointsExpiryDays,
        maxStampsPerScan: settings.maxStampsPerScan,
        maxPointsPerScan: settings.maxPointsPerScan,
      });

      setSettings(updatedSettings);
      setSaved(true);
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : t.error);
    } finally {
      setBusy(false);
    }
  }

  if (loading) return <Spinner label={t.loading} />;
  if (!business || !settings) return <Alert>{error ?? t.error}</Alert>;

  return (
    <>
      <PageHeader title={t.businessProfile} subtitle={`${business.name} · /${business.slug}`} />

      {error ? <Alert>{error}</Alert> : null}
      {saved ? <Alert tone="success">{t.success}</Alert> : null}

      <div className="mt-4 grid gap-4 md:grid-cols-2">
        <Card>
          <h2 className="mb-4 text-sm font-semibold text-slate-800">{t.branding}</h2>

          <div className="space-y-4">
            <Field label={t.name}>
              <Input
                value={settings.brandName}
                onChange={(event) => setSettings({ ...settings, brandName: event.target.value })}
              />
            </Field>

            <div className="grid grid-cols-2 gap-3">
              <Field label={t.brandColor}>
                <Input
                  type="color"
                  value={settings.brandColorHex}
                  onChange={(event) => setSettings({ ...settings, brandColorHex: event.target.value })}
                  className="h-11 p-1"
                />
              </Field>

              <Field label={t.accent}>
                <Input
                  type="color"
                  value={settings.accentColorHex}
                  onChange={(event) => setSettings({ ...settings, accentColorHex: event.target.value })}
                  className="h-11 p-1"
                />
              </Field>
            </div>

            <Field label={t.supportEmail}>
              <Input
                type="email"
                value={settings.supportEmail ?? ""}
                onChange={(event) => setSettings({ ...settings, supportEmail: event.target.value })}
              />
            </Field>
          </div>
        </Card>

        <Card>
          <h2 className="mb-4 text-sm font-semibold text-slate-800">{t.programs}</h2>

          <div className="space-y-4">
            <Field label={t.maxStampsPerScan}>
              <Input
                type="number"
                min={1}
                value={settings.maxStampsPerScan}
                onChange={(event) =>
                  setSettings({ ...settings, maxStampsPerScan: Number(event.target.value) })
                }
              />
            </Field>

            <Field label={t.maxPointsPerScan}>
              <Input
                type="number"
                min={1}
                value={settings.maxPointsPerScan}
                onChange={(event) =>
                  setSettings({ ...settings, maxPointsPerScan: Number(event.target.value) })
                }
              />
            </Field>

            <Field label={t.qrLifetime}>
              <Input
                type="number"
                min={15}
                max={600}
                value={settings.qrTokenLifetimeSeconds}
                onChange={(event) =>
                  setSettings({ ...settings, qrTokenLifetimeSeconds: Number(event.target.value) })
                }
              />
            </Field>

            <label className="flex items-center gap-3 text-sm text-slate-700">
              <input
                type="checkbox"
                checked={settings.allowSelfEnrollment}
                onChange={(event) =>
                  setSettings({ ...settings, allowSelfEnrollment: event.target.checked })
                }
                className="h-4 w-4 rounded border-slate-300"
              />
              <span>{t.selfEnrollment}</span>
            </label>
          </div>
        </Card>
      </div>

      <div className="mt-6">
        <Button onClick={() => void save()} disabled={busy}>
          {busy ? t.processing : t.save}
        </Button>
      </div>
    </>
  );
}
