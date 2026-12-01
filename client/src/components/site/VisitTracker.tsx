"use client";

import { useEffect, useRef } from "react";
import { usePathname } from "next/navigation";
import { trackVisit } from "@/lib/api-client";

/**
 * Reports each public page the visitor opens, including moves between pages inside the site. Scrolling to a section
 * (#projects) is not a new page. The admin area is never reported, and the API also leaves out the owner's own views.
 * Only the first page carries the referrer: later pages were reached from this site, and the browser's referrer
 * would still name the original source.
 */
export function VisitTracker() {
  const pathname = usePathname();
  const firstPage = useRef(true);

  useEffect(() => {
    if (!pathname || pathname === "/admin" || pathname.startsWith("/admin/")) return;
    const referrer = firstPage.current ? outsideReferrer(document.referrer) : "";
    firstPage.current = false;
    void trackVisit(pathname, referrer || undefined);
  }, [pathname]);

  return null;
}

/**
 * The referrer when it is another site, else "". A page on this site may carry a one-time token in its address (a
 * password reset link), so it is never sent. The API checks this again and drops any query.
 */
function outsideReferrer(referrer: string): string {
  if (!referrer) return "";
  try {
    return new URL(referrer).origin === window.location.origin ? "" : referrer;
  } catch {
    return "";
  }
}
