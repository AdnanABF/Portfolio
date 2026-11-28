"use client";

import { useEffect } from "react";
import "./globals.css";

/**
 * Shown only when the root layout itself fails, so it replaces the whole document: no navigation bar, no theme and
 * no site fonts. Kept to plain markup that still looks like the site.
 */
export default function GlobalError({ error, retry }: { error: unknown; retry: () => void }) {
  useEffect(() => {
    console.error(error);
  }, [error]);

  return (
    <html lang="en">
      <body className="flex min-h-screen items-center justify-center bg-background px-6 text-foreground">
        <title>Something went wrong | Adnan Bin Farook</title>
        <div className="neo-card w-full max-w-lg p-8 text-center">
          <p className="mx-auto inline-block rounded-xl border-3 border-line bg-accent-sky px-5 py-2 font-mono text-5xl font-black text-neutral-950">
            500
          </p>
          <h1 className="mt-6 text-2xl font-extrabold">Something went wrong</h1>
          <p className="mt-3 text-muted">The site could not be loaded right now. Please try again in a moment.</p>
          <div className="mt-8 flex flex-col justify-center gap-3 sm:flex-row">
            <button type="button" onClick={() => retry()} className="neo-button-primary cursor-pointer px-5 py-2.5 text-sm font-bold">
              Try again
            </button>
            {/* A plain link on purpose: the app's router may be what failed. */}
            {/* eslint-disable-next-line @next/next/no-html-link-for-pages */}
            <a href="/" className="neo-button-secondary px-5 py-2.5 text-sm font-bold">
              Back to the home page
            </a>
          </div>
        </div>
      </body>
    </html>
  );
}
