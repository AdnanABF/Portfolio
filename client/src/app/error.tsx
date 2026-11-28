"use client";

import { useEffect } from "react";
import { StatusLink, StatusPage } from "@/components/site/StatusPage";

/**
 * Shown when a page fails while loading, for example when the API cannot be reached. The navigation bar and footer
 * stay, and "Try again" loads the page again without a full reload.
 */
export default function Error({ error, retry }: { error: unknown; retry: () => void }) {
  useEffect(() => {
    console.error(error);
  }, [error]);

  return (
    <>
    {/* An error page cannot export metadata, so the tab title is set here. */}
    <title>Something went wrong | Adnan Bin Farook</title>
    <StatusPage
      code="500"
      accent="sky"
      title="Something went wrong"
      message="This page could not be loaded right now. Please try again in a moment."
    >
      <button type="button" onClick={() => retry()} className="neo-button-primary inline-flex cursor-pointer items-center justify-center px-5 py-2.5 text-sm font-bold">
        Try again
      </button>
      <StatusLink href="/" secondary>
        Back to the home page
      </StatusLink>
    </StatusPage>
    </>
  );
}
