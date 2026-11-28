"use client";

import { ExternalLink, FolderGit2, Lock, X } from "lucide-react";
import { useRouter } from "next/navigation";
import { useCallback, useEffect, useRef, useState } from "react";
import { safeHref } from "@/lib/links";
import type { ProjectItem } from "@/lib/types";

/**
 * The code and live-site links of a project. A private repository shows a lock instead of a link; clicking it asks
 * first and then opens the contact form with a request for access prefilled.
 */
export function ProjectLinks({ project, className = "" }: { project: ProjectItem; className?: string }) {
  const router = useRouter();
  const [requestOpen, setRequestOpen] = useState(false);
  const closeRef = useRef<HTMLButtonElement>(null);
  const dialogRef = useRef<HTMLDivElement>(null);

  const close = useCallback(() => setRequestOpen(false), []);
  const githubUrl = safeHref(project.githubUrl);
  const liveUrl = safeHref(project.liveUrl);

  useEffect(() => {
    if (!requestOpen) return;
    closeRef.current?.focus();
    const onKey = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        close();
        return;
      }
      if (e.key !== "Tab" || !dialogRef.current) return;
      const items = dialogRef.current.querySelectorAll<HTMLElement>(
        'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])',
      );
      if (items.length === 0) return;
      const first = items[0];
      const last = items[items.length - 1];
      if (e.shiftKey && document.activeElement === first) {
        e.preventDefault();
        last.focus();
      } else if (!e.shiftKey && document.activeElement === last) {
        e.preventDefault();
        first.focus();
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [requestOpen, close]);

  const confirmRequest = () => {
    close();
    // Step 10's contact section reads ?request= to prefill the form.
    router.push(`/?request=${project.slug}#contact`);
  };

  return (
    <>
      <div className={`flex flex-wrap items-center gap-x-5 gap-y-2 ${className}`}>
        {githubUrl &&
          (project.isPrivate ? (
            <button
              type="button"
              onClick={() => setRequestOpen(true)}
              title="Private repository — request access"
              className="flex items-center gap-2 text-sm text-muted transition-colors hover:text-foreground"
            >
              <FolderGit2 size={16} /> Code
              <Lock size={12} className="text-primary" />
            </button>
          ) : (
            <a
              href={githubUrl}
              target="_blank"
              rel="noopener noreferrer"
              className="flex items-center gap-2 text-sm text-muted transition-colors hover:text-foreground"
            >
              <FolderGit2 size={16} /> Code
            </a>
          ))}
        {liveUrl && (
          <a
            href={liveUrl}
            target="_blank"
            rel="noopener noreferrer"
            className="flex items-center gap-2 text-sm text-muted transition-colors hover:text-primary"
          >
            Live Demo <ExternalLink size={16} />
          </a>
        )}
      </div>

      {requestOpen && (
        <div
          onClick={(e) => {
            if (e.target === e.currentTarget) close();
          }}
          className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4 backdrop-blur-sm"
        >
          <div
            ref={dialogRef}
            role="dialog"
            aria-modal="true"
            aria-labelledby="private-repo-title"
            aria-describedby="private-repo-desc"
            tabIndex={-1}
            className="w-full max-w-md rounded-2xl border border-line bg-surface p-8 shadow-2xl"
          >
            <div className="mb-6 flex items-start justify-between">
              <div className="rounded-lg bg-primary/10 p-3">
                <Lock size={24} className="text-primary" />
              </div>
              <button
                ref={closeRef}
                type="button"
                onClick={close}
                aria-label="Close access request dialog"
                className="text-muted transition-colors hover:text-foreground"
              >
                <X size={20} />
              </button>
            </div>

            <h3
              id="private-repo-title"
              className="mb-2 text-2xl font-bold text-foreground"
            >
              Private Repository
            </h3>
            <p
              id="private-repo-desc"
              className="mb-8 leading-relaxed text-muted"
            >
              The source code for{" "}
              <span className="font-semibold text-foreground">
                “{project.title}”
              </span>{" "}
              is currently private. Send a request and you’ll be redirected to
              the contact form with the message prefilled.
            </p>

            <div className="flex flex-col gap-3">
              <button
                type="button"
                onClick={confirmRequest}
                className="w-full rounded-lg bg-primary py-3 font-bold text-white transition-all hover:bg-primary-strong dark:text-black"
              >
                Yes, Send Request
              </button>
              <button
                type="button"
                onClick={close}
                className="w-full rounded-lg border border-line bg-cream py-3 font-semibold text-foreground transition-all hover:bg-line/40 dark:bg-surface"
              >
                Cancel
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
