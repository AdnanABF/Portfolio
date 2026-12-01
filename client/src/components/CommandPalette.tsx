"use client";

import { useTheme } from "next-themes";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { useSiteContent } from "@/components/site/SiteContentProvider";
import { cvDownloadLink, siteFile } from "@/lib/links";
import { OPEN_COMMAND_PALETTE_EVENT } from "@/components/CommandPaletteHint";
import {
  Briefcase,
  Code2,
  FileDown,
  FolderGit2,
  Lock,
  Moon,
  Search,
  Sun,
  User,
  X,
} from "lucide-react";

interface ActionItem {
  id: string;
  title: string;
  category: "Navigation" | "Actions" | "Admin";
  icon: React.ComponentType<{ className?: string }>;
  action: () => void;
}

export function CommandPalette() {
  const [isOpen, setIsOpen] = useState(false);
  const [query, setQuery] = useState("");
  const router = useRouter();
  const { theme, setTheme } = useTheme();
  // Only a file on this site, the same check as the home page button.
  const cvUrl = siteFile(useSiteContent().profile.cvUrl);

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if ((e.metaKey || e.ctrlKey) && e.key === "k") {
        e.preventDefault();
        setIsOpen((prev) => !prev);
      }
      if (e.key === "Escape") {
        setIsOpen(false);
      }
    };
    // The shortcut hint in the corner opens the menu with a click, for visitors who don't use the keyboard.
    const handleOpen = () => setIsOpen(true);
    window.addEventListener("keydown", handleKeyDown);
    window.addEventListener(OPEN_COMMAND_PALETTE_EVENT, handleOpen);
    return () => {
      window.removeEventListener("keydown", handleKeyDown);
      window.removeEventListener(OPEN_COMMAND_PALETTE_EVENT, handleOpen);
    };
  }, []);

  const actions: ActionItem[] = [
    {
      id: "nav-about",
      title: "About Me",
      category: "Navigation",
      icon: User,
      action: () => {
        router.push("/#about");
        setIsOpen(false);
      },
    },
    {
      id: "nav-projects",
      title: "Featured Projects",
      category: "Navigation",
      icon: FolderGit2,
      action: () => {
        router.push("/#projects");
        setIsOpen(false);
      },
    },
    {
      id: "nav-experience",
      title: "Work Experience & Career",
      category: "Navigation",
      icon: Briefcase,
      action: () => {
        router.push("/#experience");
        setIsOpen(false);
      },
    },
    {
      id: "nav-skills",
      title: "Skills & Tech Stack",
      category: "Navigation",
      icon: Code2,
      action: () => {
        router.push("/#skills");
        setIsOpen(false);
      },
    },
    {
      id: "action-theme",
      title: `Toggle Theme (Current: ${theme})`,
      category: "Actions",
      icon: theme === "dark" ? Sun : Moon,
      action: () => {
        setTheme(theme === "dark" ? "light" : "dark");
        setIsOpen(false);
      },
    },
    ...(cvUrl
      ? [
          {
            id: "action-cv",
            title: "Download CV (PDF)",
            category: "Actions" as const,
            icon: FileDown,
            action: () => {
              window.open(cvDownloadLink(cvUrl, "command-palette"), "_blank");
              setIsOpen(false);
            },
          },
        ]
      : []),
    {
      id: "admin-login",
      title: "Admin CMS Portal (/admin)",
      category: "Admin",
      icon: Lock,
      action: () => {
        router.push("/admin");
        setIsOpen(false);
      },
    },
  ];

  const filtered = actions.filter((item) =>
    item.title.toLowerCase().includes(query.toLowerCase()) ||
    item.category.toLowerCase().includes(query.toLowerCase())
  );

  if (!isOpen) return null;

  return (
    <div className="fixed inset-0 z-50 flex items-start justify-center pt-24 px-4 bg-black/60 backdrop-blur-sm animate-in fade-in duration-150">
      <div className="relative w-full max-w-xl rounded-2xl border-3 border-line bg-surface p-4 shadow-[6px_6px_0px_var(--shadow-color)]">
        {/* Search Input Bar */}
        <div className="relative flex items-center border-b-2 border-line pb-3">
          <Search className="mr-3 h-5 w-5 text-muted shrink-0" />
          <input
            type="text"
            placeholder="Type a command or search (e.g. projects, theme, admin)..."
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            autoFocus
            className="w-full bg-transparent font-mono text-sm text-foreground placeholder:text-muted focus:outline-none"
          />
          <button
            onClick={() => setIsOpen(false)}
            className="ml-2 rounded-lg p-1 text-muted hover:bg-cream hover:text-foreground"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        {/* Results List */}
        <div className="mt-3 max-h-80 overflow-y-auto space-y-1">
          {filtered.length === 0 ? (
            <div className="p-4 text-center font-mono text-xs text-muted">
              No matching commands found.
            </div>
          ) : (
            filtered.map((item) => {
              const Icon = item.icon;
              return (
                <button
                  key={item.id}
                  onClick={item.action}
                  className="flex w-full items-center justify-between rounded-xl border border-transparent p-2.5 text-left text-sm transition-all hover:border-line hover:bg-cream hover:shadow-[2px_2px_0px_var(--shadow-color)]"
                >
                  <div className="flex items-center gap-3">
                    <div className="flex h-8 w-8 items-center justify-center rounded-lg border border-line bg-surface-2 text-primary">
                      <Icon className="h-4 w-4" />
                    </div>
                    <div>
                      <div className="font-semibold text-foreground">{item.title}</div>
                      <div className="font-mono text-[10px] text-muted">{item.category}</div>
                    </div>
                  </div>
                  <span className="font-mono text-xs text-muted">↵</span>
                </button>
              );
            })
          )}
        </div>

        {/* Keyboard Footer Tip */}
        <div className="mt-3 flex items-center justify-between border-t border-line/50 pt-2 font-mono text-[10px] text-muted">
          <span>Navigate with click or arrow keys</span>
          <span className="rounded bg-cream px-1.5 py-0.5 border border-line">ESC to close</span>
        </div>
      </div>
    </div>
  );
}
