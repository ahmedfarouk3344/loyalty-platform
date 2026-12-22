/**
 * Minimal type declarations for @zxing/browser.
 *
 * The published package ships no .d.ts in the build we have, and a global `declare module` keeps
 * the seam typed without turning off type checking for the rest of the app. Only the surface the
 * scanner actually uses is declared.
 */
declare module "@zxing/browser" {
  export interface Result {
    getText(): string;
  }

  export interface IScannerControls {
    stop(): void;
  }

  export class BrowserQRCodeReader {
    constructor(hints?: Map<number, unknown>, options?: unknown);

    decodeFromVideoDevice(
      deviceId: string | undefined,
      videoElement: HTMLVideoElement,
      callback: (result: Result | undefined, error: unknown, controls: IScannerControls) => void,
    ): Promise<IScannerControls>;
  }
}
