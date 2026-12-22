import type { Metadata, Viewport } from "next";
import "./globals.css";
import { LocaleProvider } from "@/lib/i18n";

// The locale provider reads the browser on the client, so pages render on demand rather than at
// build time. This opts every route into a blocking render instead of a static prerender.
export const instant = false;

export const metadata: Metadata = {
  title: "Loyalty Platform",
  description: "Digital loyalty cards for Apple Wallet and Google Wallet.",
};

export const viewport: Viewport = {
  width: "device-width",
  initialScale: 1,
  themeColor: "#0f766e",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  // Arabic is the default language, so the server renders RTL. The locale provider can switch to
  // English on the client and updates lang/dir on <html>.
  return (
    <html lang="ar" dir="rtl">
      <body className="min-h-screen bg-[var(--color-canvas)] text-[var(--color-ink)]">
        <LocaleProvider>{children}</LocaleProvider>
      </body>
    </html>
  );
}
