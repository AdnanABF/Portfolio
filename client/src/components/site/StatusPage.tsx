import type { ReactNode } from "react";
import Link from "next/link";

const ACCENTS = {
  yellow: "bg-accent-yellow",
  coral: "bg-accent-coral",
  sky: "bg-accent-sky",
} as const;

/**
 * The page shown instead of the content when something stops the visitor: a page that does not exist, one they may
 * not see, or an error. A big status code, one sentence of explanation, and a way out.
 */
export function StatusPage({
  code,
  title,
  message,
  accent = "yellow",
  children,
}: {
  code: string;
  title: string;
  message: string;
  accent?: keyof typeof ACCENTS;
  /** The ways out (buttons or links). Leave out for the default: back to the home page. */
  children?: ReactNode;
}) {
  return (
    <section className="flex flex-1 items-center justify-center px-6 pt-28 pb-16">
      <div className="neo-card w-full max-w-lg p-8 text-center md:p-10">
        <p
          className={`mx-auto inline-block rounded-xl border-3 border-line px-5 py-2 font-mono text-5xl font-black tracking-tight text-neutral-950 shadow-[4px_4px_0px_var(--shadow-color)] md:text-6xl ${ACCENTS[accent]}`}
        >
          {code}
        </p>
        <h1 className="mt-6 text-2xl font-extrabold tracking-tight text-foreground md:text-3xl">{title}</h1>
        <p className="mt-3 leading-relaxed text-muted">{message}</p>
        <div className="mt-8 flex flex-col items-stretch justify-center gap-3 sm:flex-row sm:items-center">
          {children ?? <StatusLink href="/">Back to the home page</StatusLink>}
        </div>
      </div>
    </section>
  );
}

/** A way out of a status page: the main one is filled, the others are outlined. */
export function StatusLink({ href, secondary = false, children }: { href: string; secondary?: boolean; children: ReactNode }) {
  return (
    <Link href={href} className={`${secondary ? "neo-button-secondary" : "neo-button-primary"} inline-flex items-center justify-center px-5 py-2.5 text-sm font-bold`}>
      {children}
    </Link>
  );
}
