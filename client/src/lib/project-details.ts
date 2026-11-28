/**
 * A project's details text can start with a badge line, such as "**Ongoing, 2025** · React, NestJS". That line is
 * shown as a badge (on the home page and above the title) instead of as text.
 *
 * Only a line that is nothing but a bold label, optionally followed by "·" and more, counts. A paragraph that merely
 * starts in bold ("**Important:** this is real text") is ordinary text and is kept.
 */
const BADGE_LINE = /^\*\*([^*\n]+)\*\*[ \t]*(?:·[^\n]*)?[ \t]*(?:\r?\n|$)/;

export function splitBadge(markdown: string | null | undefined): { badge?: string; body: string } {
  const text = markdown ?? "";
  const match = BADGE_LINE.exec(text);
  if (!match) return { body: text.trim() };
  return { badge: match[1].trim(), body: text.slice(match[0].length).trim() };
}
