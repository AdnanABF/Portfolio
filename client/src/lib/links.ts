import type { MouseEvent } from "react";

/**
 * Checks for addresses that come from stored content (links, project addresses, images) before they reach the page.
 * The API already refuses unsafe addresses when they are saved; this is the second line, so an old or hand-edited
 * value can never turn into a `javascript:` link or load a picture from another site.
 */

/** Same rule as the API's HomepageContentValidator.IsSafeUrl: this site's paths, https, mailto and tel. */
export function safeHref(url: string | null | undefined): string | undefined {
  const value = url?.trim();
  if (!value) return undefined;
  if (/[\u0000-\u001f\u007f\\ ]/.test(value)) return undefined;
  if (value.startsWith("/")) return value.startsWith("//") ? undefined : value;
  return /^(https:\/\/|mailto:|tel:)/i.test(value) ? value : undefined;
}

/** Same rule as the API's IsSiteFile: a picture or the CV must be a file on this site, never a link elsewhere. */
export function siteFile(url: string | null | undefined): string | undefined {
  const value = safeHref(url);
  return value?.startsWith("/") ? value : undefined;
}

/** A file uploaded in the admin hub, served by the API. Its access is checked per request, so it is never optimised. */
export function isUploadedFile(url: string): boolean {
  return url.startsWith("/api/media/") || url.startsWith("/media/");
}

/** Opens in a new tab: an address on another site (mail and phone links open the visitor's own app instead). */
export function opensNewTab(url: string): boolean {
  return /^https:\/\//i.test(url);
}

/** The CV buttons that may mark a download; the API ignores any other value. */
export type CvDownloadSource = "home" | "command-palette";

/**
 * The CV address with `?via=<button>` added. The buttons add it only when clicked (not in the page's HTML), so a
 * crawler reading the page gets the plain address and the API can tell a click on the site from a direct fetch.
 */
export function cvDownloadLink(url: string, via: CvDownloadSource): string {
  const [path, hash = ""] = url.split("#");
  const separator = path.includes("?") ? "&" : "?";
  return `${path}${separator}via=${via}${hash ? `#${hash}` : ""}`;
}

/**
 * For a CV link's onClick and onAuxClick: marks the link for this one left or middle click, then puts the plain
 * address back. The browser reads the address right after the handler, so the download carries the marker, while a
 * later "Copy link" on the button gets the plain address. A right click is left alone on purpose: the menu can't tell
 * "Save link as" from "Copy link".
 * Not covered: a CV opened in a new tab keeps the marker in that tab's address, so a copy shared from there still
 * counts as a click on the site. The labels are an estimate, so this is accepted.
 */
export function markCvClick(event: MouseEvent<HTMLAnchorElement>, url: string, via: CvDownloadSource): void {
  if (event.button !== 0 && event.button !== 1) return;
  const link = event.currentTarget;
  link.href = cvDownloadLink(url, via);
  setTimeout(() => {
    link.href = url;
  }, 0);
}
