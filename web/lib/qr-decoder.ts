/**
 * QR decoding for the staff scanner.
 *
 * ZXing is the primary decoder. It works in every browser the staff might use, including Safari on
 * iOS, where BarcodeDetector does not exist. When ZXing cannot start for any reason the seam falls
 * back to the browser's native BarcodeDetector, and the scanner page always offers manual entry as
 * the last resort.
 */

import { BrowserQRCodeReader, type IScannerControls } from "@zxing/browser";

type DetectedBarcode = { rawValue: string };

type BarcodeDetectorLike = {
  detect: (source: CanvasImageSource) => Promise<DetectedBarcode[]>;
};

type BarcodeDetectorCtor = new (options?: { formats?: string[] }) => BarcodeDetectorLike;

export type QrScannerHandle = {
  stop: () => void;
  /** Which decoder actually ran, so the UI can be honest about it. */
  decoder: "zxing" | "native";
};

export function isNativeQrSupported(): boolean {
  return typeof window !== "undefined" && "BarcodeDetector" in window;
}

/**
 * Starts decoding QR codes from a video element and calling `onResult` for each distinct value.
 * The caller still de-duplicates and the server burns each nonce, so a repeated frame cannot be
 * spent twice.
 */
export async function startQrScanner(
  video: HTMLVideoElement,
  onResult: (value: string) => void,
): Promise<QrScannerHandle> {
  let lastValue = "";

  const emit = (raw: string | undefined) => {
    const value = raw?.trim();
    if (!value || value === lastValue) return;
    lastValue = value;
    onResult(value);
  };

  try {
    const reader = new BrowserQRCodeReader();

    // `undefined` lets ZXing choose the environment-facing camera, which is what staff need.
    const controls: IScannerControls = await reader.decodeFromVideoDevice(
      undefined,
      video,
      (result) => {
        if (result) emit(result.getText());
      },
    );

    return { stop: () => controls.stop(), decoder: "zxing" };
  } catch {
    return startNativeScanner(video, emit);
  }
}

async function startNativeScanner(
  video: HTMLVideoElement,
  emit: (raw: string | undefined) => void,
): Promise<QrScannerHandle> {
  const globalWithDetector = window as unknown as { BarcodeDetector?: BarcodeDetectorCtor };
  const Detector = globalWithDetector.BarcodeDetector;

  if (!Detector) throw new Error("no-qr-decoder-available");

  const detector = new Detector({ formats: ["qr_code"] });
  let running = true;

  const tick = async () => {
    if (!running) return;

    if (video.readyState === video.HAVE_ENOUGH_DATA) {
      try {
        const results = await detector.detect(video);
        emit(results[0]?.rawValue);
      } catch {
        // An undecodable frame is normal; keep scanning.
      }
    }

    if (running) window.setTimeout(tick, 300);
  };

  void tick();

  return {
    stop: () => {
      running = false;
    },
    decoder: "native",
  };
}
