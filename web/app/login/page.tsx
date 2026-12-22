"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { LocaleSwitcher } from "@/components/LocaleSwitcher";
import { Alert, Button, Card, Field, Input } from "@/components/ui";
import { apiPost, ApiError, tokens } from "@/lib/api";
import { useLocale } from "@/lib/i18n";
import type { AuthResponse } from "@/lib/types";

export default function LoginPage() {
  const router = useRouter();
  const { t } = useLocale();

  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: React.FormEvent) {
    event.preventDefault();
    setError(null);
    setBusy(true);

    try {
      const auth = await apiPost<AuthResponse>(
        "/api/auth/login",
        { email: email.trim(), password },
        true,
      );

      tokens.save(auth.accessToken, auth.refreshToken);
      tokens.saveTenant(auth.tenant.slug);
      router.push("/dashboard");
    } catch (caught) {
      setError(caught instanceof ApiError && caught.status === 400 ? t.loginFailed : t.error);
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="mx-auto flex min-h-screen max-w-sm flex-col justify-center px-5 py-12">
      <div className="mb-6 flex items-center justify-between">
        <span className="text-sm font-semibold text-teal-700">Loyalty Platform</span>
        <LocaleSwitcher />
      </div>

      <Card>
        <h1 className="mb-5 text-xl font-bold text-slate-900">{t.signIn}</h1>

        <form onSubmit={submit} className="space-y-4">
          <Field label={t.email}>
            <Input
              type="email"
              required
              autoComplete="email"
              value={email}
              onChange={(event) => setEmail(event.target.value)}
            />
          </Field>

          <Field label={t.password}>
            <Input
              type="password"
              required
              autoComplete="current-password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
          </Field>

          {error ? <Alert>{error}</Alert> : null}

          <Button type="submit" full disabled={busy}>
            {busy ? t.processing : t.signIn}
          </Button>
        </form>
      </Card>
    </main>
  );
}
