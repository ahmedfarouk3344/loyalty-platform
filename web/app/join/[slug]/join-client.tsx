"use client";

import { useEffect, useState } from "react";
import { LocaleSwitcher } from "@/components/LocaleSwitcher";
import { Alert, Button, Card, Field, Input, Spinner } from "@/components/ui";
import { apiGet, apiPost, ApiError } from "@/lib/api";
import { useLocale } from "@/lib/i18n";
import type { EnrollResult, PublicProgram } from "@/lib/types";

export function JoinClient({ slug }: { slug: string }) {
  const { t } = useLocale();

  const [program, setProgram] = useState<PublicProgram | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [fullName, setFullName] = useState("");
  const [phone, setPhone] = useState("");
  const [consent, setConsent] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [result, setResult] = useState<EnrollResult | null>(null);

  useEffect(() => {
    if (!slug) return;
    apiGet<PublicProgram>(`/api/public/${slug}`, true)
      .then(setProgram)
      .catch((error: unknown) => setLoadError(error instanceof ApiError ? error.message : "error"));
  }, [slug]);

  async function enroll(event: React.FormEvent) {
    event.preventDefault();
    setSubmitError(null);
    setSubmitting(true);

    try {
      const enrollment = await apiPost<EnrollResult>(
        `/api/public/${slug}/enroll`,
        { fullName: fullName.trim(), phone: phone.trim(), acceptTerms: consent },
        true,
      );
      setResult(enrollment);
    } catch (error) {
      setSubmitError(error instanceof ApiError ? error.message : t.enrollFailed);
    } finally {
      setSubmitting(false);
    }
  }

  if (loadError) {
    return (
      <main className="mx-auto max-w-md px-5 py-16">
        <Alert>{loadError}</Alert>
      </main>
    );
  }

  if (!program) {
    return (
      <main className="mx-auto max-w-md px-5 py-16">
        <Spinner label={t.loading} />
      </main>
    );
  }

  const brand = program.brandColorHex || "#0f766e";

  return (
    <main className="mx-auto max-w-md px-5 py-10">
      <div className="mb-6 flex items-center justify-between">
        <span className="text-xs font-semibold tracking-wide text-slate-500 uppercase">
          {program.businessName}
        </span>
        <LocaleSwitcher />
      </div>

      <div
        className="rounded-3xl p-6 text-white shadow-lg"
        style={{ background: `linear-gradient(135deg, ${brand}, ${program.accentColorHex || "#f59e0b"})` }}
      >
        <p className="text-sm opacity-90">{program.brandName}</p>
        <h1 className="mt-2 text-2xl font-bold">{program.programName}</h1>
        {program.programDescription ? (
          <p className="mt-2 text-sm opacity-90">{program.programDescription}</p>
        ) : null}
        <p className="mt-4 text-xs opacity-80">
          {program.programType === "Stamp" ? `${t.stampGoal}: ${program.stampGoal}` : program.programType}
        </p>
      </div>

      {result ? (
        <div className="mt-6 space-y-4">
          <Alert tone="success">{t.enrolled}</Alert>

          <Card>
            <div className="text-xs font-medium tracking-wide text-slate-500 uppercase">{t.cardNumber}</div>
            <div className="mt-1 font-mono text-2xl font-bold tracking-widest text-slate-900">
              {result.cardNumber}
            </div>
            <p className="mt-2 text-sm text-slate-600">
              {result.customerName} · {result.programName}
            </p>

            <div className="mt-5 space-y-2">
              {result.googleWalletSaveUrl ? (
                <a
                  href={result.googleWalletSaveUrl}
                  className="flex w-full items-center justify-center rounded-xl bg-slate-900 px-4 py-3 text-sm font-semibold text-white hover:bg-slate-800"
                >
                  {t.addToGoogleWallet}
                </a>
              ) : null}

              {result.appleWalletPassUrl ? (
                <a
                  href={result.appleWalletPassUrl}
                  className="flex w-full items-center justify-center rounded-xl border border-slate-300 px-4 py-3 text-sm font-semibold text-slate-800"
                >
                  Apple Wallet
                </a>
              ) : (
                <p className="text-xs text-slate-500">{t.appleUnavailable}</p>
              )}
            </div>
          </Card>
        </div>
      ) : (
        <form onSubmit={enroll} className="mt-6">
          <Card>
            <div className="space-y-4">
              <Field label={t.fullName}>
                <Input
                  required
                  minLength={2}
                  value={fullName}
                  onChange={(event) => setFullName(event.target.value)}
                  autoComplete="name"
                />
              </Field>

              <Field label={t.phone} hint={t.phoneHint}>
                <Input
                  required
                  inputMode="tel"
                  pattern="\+?[0-9]{8,15}"
                  value={phone}
                  onChange={(event) => setPhone(event.target.value)}
                  autoComplete="tel"
                  dir="ltr"
                  className="text-start"
                />
              </Field>

              <label className="flex items-start gap-3 text-sm text-slate-600">
                <input
                  type="checkbox"
                  required
                  checked={consent}
                  onChange={(event) => setConsent(event.target.checked)}
                  className="mt-1 h-4 w-4 rounded border-slate-300"
                />
                <span>{t.consent}</span>
              </label>

              {submitError ? <Alert>{submitError}</Alert> : null}

              <Button type="submit" full disabled={submitting || !program.allowSelfEnrollment}>
                {submitting ? t.processing : t.join}
              </Button>
            </div>
          </Card>
        </form>
      )}
    </main>
  );
}
