"use client";

import { useSyncExternalStore } from "react";
import { Command } from "lucide-react";

/** Sent on window to open the quick menu (CommandPalette listens for it). */
export const OPEN_COMMAND_PALETTE_EVENT = "open-command-palette";

const noSubscription = () => () => {};
const isApple = () => /Mac|iPhone|iPad|iPod/i.test(navigator.userAgent);

/**
 * Tells visitors the quick menu exists: the shortcut is invisible otherwise. Shown from tablet width up (phones have no
 * shortcut), and a click opens the menu too.
 */
export function CommandPaletteHint() {
  // The server cannot know the visitor's system, so it renders "Ctrl" and the browser switches to ⌘ on a Mac.
  const apple = useSyncExternalStore(noSubscription, isApple, () => false);

  return (
    <button
      type="button"
      onClick={() => window.dispatchEvent(new Event(OPEN_COMMAND_PALETTE_EVENT))}
      className="hidden items-center gap-2 rounded-full border-2 border-line bg-surface/90 px-3 py-1 font-mono text-[11px] font-bold text-muted shadow-[2px_2px_0px_var(--shadow-color)] backdrop-blur-md transition-all hover:-translate-x-0.5 hover:-translate-y-0.5 hover:text-foreground sm:inline-flex cursor-pointer"
      title="Open the quick menu"
    >
      <Command className="h-3 w-3" aria-hidden="true" />
      <span>
        <kbd className="rounded border border-line bg-surface-2 px-1 py-px font-mono text-[10px] text-foreground">
          {apple ? "⌘" : "Ctrl"} K
        </kbd>{" "}
        Quick menu
      </span>
    </button>
  );
}
