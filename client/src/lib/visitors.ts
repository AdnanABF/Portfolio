/** Formatting for what the API records about a visitor (place, device), shared by the activity and visits pages. */

/** "City, Region, Country", leaving out unknown and repeated parts (Singapore, Singapore, Singapore). */
export function placeOf(...parts: (string | null | undefined)[]): string {
  const kept: string[] = [];
  for (const part of parts) {
    const value = part?.trim();
    if (value && !kept.includes(value)) kept.push(value);
  }
  return kept.join(", ");
}

/** "Chrome 131 on Android 14 (Pixel 8)", from whichever parts are known. */
export function deviceSummary(d: { browser?: string; browserVersion?: string; os?: string; deviceModel?: string }): string {
  const browser = [d.browser, d.browserVersion].filter(Boolean).join(" ");
  const text = d.os ? (browser ? `${browser} on ${d.os}` : d.os) : browser;
  return d.deviceModel ? (text ? `${text} (${d.deviceModel})` : d.deviceModel) : text;
}

/** Which CV button a download came from, in words. */
export function cvSourceLabel(source: unknown): string {
  if (source === "home") return "Home page button";
  if (source === "command-palette") return "Quick menu (Ctrl+K)";
  return "Opened directly";
}
