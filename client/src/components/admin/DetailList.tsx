import type { ReactNode } from "react";

export interface DetailItem {
  label: string;
  value: ReactNode;
  /** Long machine text (User-Agent, ids): monospace and allowed to wrap anywhere. */
  mono?: boolean;
}

/** The label / value grid shown when a log or visit row is expanded. Empty values are left out. */
export function DetailList({ items }: { items: DetailItem[] }) {
  const shown = items.filter((item) => item.value !== "" && item.value !== null && item.value !== undefined);
  if (shown.length === 0) return <p className="font-mono text-xs text-muted">No further details.</p>;

  return (
    <dl className="grid grid-cols-1 gap-x-4 gap-y-2 text-xs sm:grid-cols-[9rem_1fr]">
      {shown.map((item, index) => (
        // Details come from stored JSON, so two rows may share a label; the position keeps keys unique.
        <div key={`${index}-${item.label}`} className="contents">
          <dt className="font-mono text-[11px] font-bold text-muted">{item.label}</dt>
          <dd className={`min-w-0 text-foreground ${item.mono ? "break-all font-mono text-[11px]" : "break-words"}`}>
            {item.value}
          </dd>
        </div>
      ))}
    </dl>
  );
}

/** The credit DB-IP's free licence (CC BY 4.0) asks for wherever its locations are shown. */
export function LocationCredit() {
  return (
    <p className="mt-8 font-mono text-[10px] text-muted">
      Locations are estimates from the visitor&apos;s IP address.{" "}
      <a href="https://db-ip.com" target="_blank" rel="noopener noreferrer" className="underline hover:text-primary">
        IP Geolocation by DB-IP
      </a>
      .
    </p>
  );
}
