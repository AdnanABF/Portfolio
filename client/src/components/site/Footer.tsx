"use client";

import { Suspense } from "react";
import { SocialLink } from "@/components/bento/SocialIcons";
import { useSiteContent } from "./SiteContentProvider";
import { YearNow } from "./YearNow";

/**
 * The bottom of every page: the owner's links as small icons (the same list the admin hub manages under Links), and
 * the copyright line with the current year and the name from the home page content.
 */
export function Footer() {
  const { profile, links } = useSiteContent();

  return (
    <footer className="border-t border-line bg-surface py-8 text-center">
      <div className="mx-auto flex max-w-7xl flex-col items-center gap-4 px-6">
        {links.length > 0 ? (
          <nav aria-label="Elsewhere" className="flex flex-wrap items-center justify-center gap-3">
            {links.map((link) => (
              <SocialLink key={link.id} link={link} small />
            ))}
          </nav>
        ) : null}
        <p className="font-mono text-sm text-muted">
          ©{" "}
          <Suspense fallback="…">
            <YearNow />
          </Suspense>{" "}
          {profile.name}
        </p>
      </div>
    </footer>
  );
}
