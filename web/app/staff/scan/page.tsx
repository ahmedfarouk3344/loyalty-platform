"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { LocaleSwitcher } from "@/components/LocaleSwitcher";
import { Alert, Button, Card, Field, Input, Spinner } from "@/components/ui";
import { apiPost, ApiError, tokens } from "@/lib/api";
import { useLocale } from "@/lib/i18n";
import { startQrScanner, type QrScannerHandle } from "@/lib/qr-decoder";
import type { OperationResult, ScannerCard } from "@/lib/types";

type CameraState = "idle" | "starting" | "live" | "denied" | "unsupported";

export default function ScanPage() {
  const { t } = useLocale();

  const videoRef = useRef<HTMLVideoElement | null>(null);
  const streamRef = useRef<MediaStream | null>(null);
  const scannerRef = useRef<QrScannerHandle | null>(null);

  const [camera, setCamera] = useState<CameraState>("idle");
  const [card, setCard] = useState<ScannerCard | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [manual, setManual] = useState("");
  const lastTokenRef = useRef<string | null>(null);

  const stopCamera = useCallback(() => {
    scannerRef.current?.stop();
    scannerRef.current = null;
    streamRef.current?.getTracks().forEach((track) => track.stop());
    streamRef.current = null;
    setCamera("idle");
  }, []);

  useEffect(() => () => stopCamera(), [stopCamera]);

  const validate = useCallback(
    async (body: { token?: string; query?: string }) => {
      setError(null);
      setNotice(null);
      setBusy("validate");

      try {
        const endpoint = body.token ? "/api/scanner/validate" : "/api/scanner/lookup";
        const found = await apiPost<ScannerCard>(endpoint, body);
        setCard(found);
        stopCamera();
      } catch (caught) {
        if (caught instanceof ApiError && caught.code === "duplicate_scan") {
          // The server burned this nonce already. The UI refuses it too, and says why.
          setError(t.duplicateScan);
        } else if (caught instanceof ApiError && caught.status === 404) {
          setError(t.customerNotFound);
        } else if (caught instanceof ApiError && caught.status === 401) {
          setError(t.sessionExpired);
        } else {
          setError(caught instanceof ApiError ? caught.message : t.error);
        }
      } finally {
        setBusy(null);
      }
    },
    [stopCamera, t],
  );

  async function startCamera() {
    setError(null);
    setNotice(null);

    setCamera("starting");

    try {
      // Rear camera first: staff scan a customer's screen, not a selfie.
      const stream = await navigator.mediaDevices.getUserMedia({
        video: { facingMode: { ideal: "environment" } },
        audio: false,
      });

      streamRef.current = stream;

      if (videoRef.current) {
        videoRef.current.srcObject = stream;
        await videoRef.current.play();
      }

      setCamera("live");

      if (videoRef.current) {
        scannerRef.current = await startQrScanner(videoRef.current, (value) => {
          // Ignore repeats of the same token: a stationary camera would otherwise fire constantly.
          if (lastTokenRef.current === value) return;
          lastTokenRef.current = value;
          void validate({ token: value });
        });
      }
    } catch {
      setCamera("denied");
      setError(t.cameraDenied);
    }
  }

  async function act(kind: "stamps" | "points" | "redeem", rewardId?: string) {
    if (!card) return;

    setError(null);
    setNotice(null);
    setBusy(kind);

    try {
      const body =
        kind === "redeem"
          ? { cardNumber: card.cardNumber, rewardId }
          : kind === "stamps"
            ? { cardNumber: card.cardNumber, stamps: 1 }
            : { cardNumber: card.cardNumber, points: 1 };

      const result = await apiPost<OperationResult>(`/api/scanner/${kind}`, body);

      setCard({ ...card, pointsBalance: result.pointsBalance, stampsBalance: result.stampsBalance });
      setNotice(
        result.redemptionCode
          ? `${t.success} · ${result.redemptionCode}`
          : result.rewardReady
            ? t.rewardReady
            : t.success,
      );
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : t.error);
    } finally {
      setBusy(null);
    }
  }

  function reset() {
    setCard(null);
    setError(null);
    setNotice(null);
    lastTokenRef.current = null;
    setManual("");
  }

  const signedIn = typeof window !== "undefined" && Boolean(tokens.access);

  return (
    <main className="mx-auto max-w-md px-5 py-8">
      <div className="mb-5 flex items-center justify-between">
        <h1 className="text-lg font-bold text-slate-900">{t.scanTitle}</h1>
        <LocaleSwitcher />
      </div>

      {!signedIn ? (
        <Alert tone="info">{t.sessionExpired}</Alert>
      ) : null}

      {card ? (
        <div className="space-y-4">
          <Card>
            <div className="flex items-start justify-between">
              <div>
                <p className="text-xs font-medium tracking-wide text-slate-500 uppercase">{t.customer}</p>
                <p className="mt-1 text-lg font-bold text-slate-900">{card.customerName}</p>
                <p className="font-mono text-xs text-slate-500">{card.cardNumber}</p>
              </div>
              <span className="rounded-full bg-teal-50 px-2.5 py-1 text-xs font-semibold text-teal-800">
                {card.programName}
              </span>
            </div>

            <div className="mt-4 grid grid-cols-3 gap-2 text-center">
              <div className="rounded-xl bg-slate-50 py-3">
                <div className="text-xl font-bold text-slate-900">{card.stampsBalance}</div>
                <div className="text-xs text-slate-500">{t.stamps}</div>
              </div>
              <div className="rounded-xl bg-slate-50 py-3">
                <div className="text-xl font-bold text-slate-900">{card.pointsBalance}</div>
                <div className="text-xs text-slate-500">{t.points}</div>
              </div>
              <div className="rounded-xl bg-slate-50 py-3">
                <div className="text-xl font-bold text-slate-900">{card.visitsCount}</div>
                <div className="text-xs text-slate-500">{t.visits}</div>
              </div>
            </div>

            {card.stampGoal > 0 ? (
              <p className="mt-3 text-xs text-slate-500">
                {t.stampGoal}: {card.stampGoal}
              </p>
            ) : null}
          </Card>

          {notice ? <Alert tone="success">{notice}</Alert> : null}
          {error ? <Alert>{error}</Alert> : null}

          <div className="grid gap-2">
            <Button onClick={() => act("stamps")} disabled={busy !== null} full>
              {busy === "stamps" ? t.processing : t.addStamp}
            </Button>
            <Button onClick={() => act("points")} variant="secondary" disabled={busy !== null} full>
              {busy === "points" ? t.processing : t.addPoints}
            </Button>

            {card.redeemableRewards.filter((reward) => reward.isAffordable).map((reward) => (
              <Button
                key={reward.id}
                onClick={() => act("redeem", reward.id)}
                variant="secondary"
                disabled={busy !== null}
                full
              >
                {t.redeem} · {reward.name}
              </Button>
            ))}

            <Button onClick={reset} variant="ghost" full>
              {t.scanAgain}
            </Button>
          </div>
        </div>
      ) : (
        <div className="space-y-4">
          <Card>
            <div className="relative overflow-hidden rounded-xl bg-slate-900">
              <video
                ref={videoRef}
                playsInline
                muted
                className="aspect-square w-full object-cover"
              />
              {camera !== "live" ? (
                <div className="absolute inset-0 flex items-center justify-center p-6 text-center text-sm text-slate-300">
                  {t.scanHint}
                </div>
              ) : null}
            </div>

            <div className="mt-4">
              {camera === "live" ? (
                <Button onClick={stopCamera} variant="secondary" full>
                  {t.stopCamera}
                </Button>
              ) : (
                <Button onClick={startCamera} disabled={camera === "starting"} full>
                  {camera === "starting" ? t.loading : t.startCamera}
                </Button>
              )}
            </div>

            {busy === "validate" ? (
              <div className="mt-3">
                <Spinner label={t.processing} />
              </div>
            ) : null}

            {error ? (
              <div className="mt-3">
                <Alert>{error}</Alert>
              </div>
            ) : null}
          </Card>

          <Card>
            <p className="mb-3 text-sm font-semibold text-slate-800">{t.manualEntry}</p>
            <form
              className="space-y-3"
              onSubmit={(event) => {
                event.preventDefault();
                if (manual.trim()) void validate({ query: manual.trim() });
              }}
            >
              <Field label={t.cardNumber}>
                <Input
                  value={manual}
                  onChange={(event) => setManual(event.target.value)}
                  autoComplete="off"
                  placeholder="CARD000001"
                  dir="ltr"
                  className="text-start"
                />
              </Field>
              <Button type="submit" full disabled={busy !== null || !manual.trim()}>
                {t.validate}
              </Button>
            </form>
          </Card>
        </div>
      )}
    </main>
  );
}
