"use client";

import { Suspense, useState, type ReactNode } from "react";
import Link from "next/link";
import { ArrowLeft, ChevronDown, ChevronRight, CircleAlert, History, ListFilter, Loader2, RefreshCw } from "lucide-react";
import { DetailList, LocationCredit, type DetailItem } from "@/components/admin/DetailList";
import { ListToolbar } from "@/components/admin/ListToolbar";
import { Pagination } from "@/components/admin/Pagination";
import { Dropdown } from "@/components/ui/Dropdown";
import { PAGE_SIZES, useAdminList } from "@/hooks/useAdminList";
import { getAdminActivity } from "@/lib/api-client";
import type { ActivityLogItem, ActivityLogPage } from "@/lib/types";
import { cvSourceLabel, placeOf } from "@/lib/visitors";

const FILTER_KEYS = ["action", "entity"];

/** The API's label for a CV download (in the entry's details), shown as a tag. */
const CV_LABEL_TAGS: Record<string, { text: string; className: string }> = {
  bot: { text: "BOT", className: "border-accent-coral bg-accent-coral/15 text-accent-coral" },
  "likely-human": { text: "LIKELY HUMAN", className: "border-accent-mint bg-accent-mint/15 text-accent-mint" },
  unsure: { text: "UNSURE", className: "border-accent-yellow bg-accent-yellow/20 text-foreground" },
};

/** The entry's details as an object, or null when there are none or they are not a JSON object. */
function parseDetails(detailsJson?: string): Record<string, unknown> | null {
  if (!detailsJson) return null;
  try {
    const value: unknown = JSON.parse(detailsJson);
    return value && typeof value === "object" && !Array.isArray(value) ? (value as Record<string, unknown>) : null;
  } catch {
    return null;
  }
}

function cvLabelTag(action: string, details: Record<string, unknown> | null) {
  if (!action.startsWith("CV_DOWNLOAD")) return null;
  // Entries logged before labels existed have no details: the action still tells a bot apart.
  let label = action === "CV_DOWNLOAD_BOT" ? "bot" : "unsure";
  if (typeof details?.label === "string" && Object.hasOwn(CV_LABEL_TAGS, details.label)) label = details.label;
  return CV_LABEL_TAGS[label];
}

/** Names for the detail keys the API writes; any other key is shown as a sentence-case version of itself. */
const DETAIL_LABELS: Record<string, string> = {
  label: "Label",
  source: "Button",
  countryName: "Country",
  country: "Country code",
  region: "Region",
  city: "City",
  deviceType: "Device type",
  deviceModel: "Model",
  browser: "Browser",
  os: "System",
  referrer: "Referrer",
  userAgent: "User-Agent",
  alertSent: "Alert email",
  file: "File",
};
const LABEL_WORDS: Record<string, string> = {
  bot: "Bot or script",
  "likely-human": "Likely a person",
  unsure: "Unsure (opened directly)",
};
const MONO_KEYS = new Set(["userAgent", "referrer", "country"]);

function detailLabel(key: string): string {
  if (Object.hasOwn(DETAIL_LABELS, key)) return DETAIL_LABELS[key];
  const words = key.replace(/([a-z0-9])([A-Z])/g, "$1 $2").replace(/[_-]+/g, " ").trim().toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

function detailValue(key: string, value: unknown, action: string): ReactNode {
  if (key === "source" && action.startsWith("CV_DOWNLOAD")) return cvSourceLabel(value);
  if (key === "alertSent") return value ? "Sent" : "Not sent";
  if (key === "label" && typeof value === "string" && Object.hasOwn(LABEL_WORDS, value)) return LABEL_WORDS[value];
  if (value === null || value === undefined || value === "") return "";
  if (typeof value === "boolean") return value ? "Yes" : "No";
  if (typeof value === "object") {
    return <pre className="whitespace-pre-wrap break-all font-mono text-[11px]">{JSON.stringify(value, null, 2)}</pre>;
  }
  return String(value);
}

/** Everything known about an entry, for its expanded view. */
function entryDetails(log: ActivityLogItem, details: Record<string, unknown> | null): DetailItem[] {
  const items: DetailItem[] = [
    { label: "Time", value: new Date(log.timestamp).toLocaleString(undefined, { dateStyle: "full", timeStyle: "medium" }) },
    { label: "By", value: log.userEmail || "System" },
    { label: "Entity", value: [log.entityType, log.entityId].filter(Boolean).join(" "), mono: true },
    { label: "IP address", value: log.ipAddress, mono: true },
    { label: "Device", value: log.deviceInfo },
  ];
  if (details) {
    for (const [key, value] of Object.entries(details)) {
      // The country name is shown; the code only when there is no name. "GLOBAL" is how older entries said "unknown".
      if (key === "country" && ((typeof details.countryName === "string" && details.countryName) || value === "GLOBAL")) continue;
      items.push({ label: detailLabel(key), value: detailValue(key, value, log.action), mono: MONO_KEYS.has(key) });
    }
  } else if (log.detailsJson) {
    items.push({
      label: "Details",
      value: <pre className="whitespace-pre-wrap break-all font-mono text-[11px]">{log.detailsJson}</pre>,
    });
  }
  return items;
}

/** "Kuwait City, Al Asimah, Kuwait" from an entry's details, when it has a location. */
function detailsPlace(details: Record<string, unknown> | null): string {
  if (!details) return "";
  const text = (key: string) => (typeof details[key] === "string" ? (details[key] as string) : "");
  return placeOf(text("city"), text("region"), text("countryName"));
}

function ActivityContent() {
  const list = useAdminList<ActivityLogPage>({
    filterKeys: FILTER_KEYS,
    fetchPage: (query) =>
      getAdminActivity({
        search: query.search,
        action: query.action as string | undefined,
        entityType: query.entity as string | undefined,
        from: query.from,
        to: query.to,
        page: query.page,
        pageSize: query.pageSize,
      }),
  });

  // The expanded entry is reset whenever the filters or the page change.
  const [expanded, setExpanded] = useState<{ key: string; id: string | null }>({ key: list.queryKey, id: null });
  const expandedId = expanded.key === list.queryKey ? expanded.id : null;
  const toggle = (id: string) => setExpanded({ key: list.queryKey, id: expandedId === id ? null : id });

  const { data, loading, failed } = list;
  const logs = data?.items ?? [];
  const totalCount = data?.totalCount ?? 0;

  // Keep a filter that is not in the list (for example from a bookmark) selectable, so the dropdown shows it.
  const withCurrent = (values: string[] | undefined, current: string) =>
    current && !(values ?? []).includes(current) ? [current, ...(values ?? [])] : (values ?? []);
  const actionOptions = [
    { value: "", label: "All actions" },
    ...withCurrent(data?.actions, list.filters.action).map((value) => ({ value, label: value })),
  ];
  const entityOptions = [
    { value: "", label: "All entities" },
    ...withCurrent(data?.entityTypes, list.filters.entity).map((value) => ({ value, label: value })),
  ];

  return (
    <div className="min-h-screen bg-background pt-28 pb-16 px-4 sm:px-8">
      <div className="mx-auto max-w-5xl">
        <Link
          href="/admin"
          className="inline-flex items-center gap-1.5 font-mono text-xs font-bold text-muted hover:text-primary mb-6"
        >
          <ArrowLeft className="h-3.5 w-3.5" />
          <span>Back to Dashboard</span>
        </Link>

        <div className="flex flex-col sm:flex-row sm:items-center sm:justify-between border-b-2 border-line pb-6 gap-4">
          <div>
            <span className="font-mono text-xs font-bold text-accent-violet">{"// AUDIT TRAIL"}</span>
            <h1 className="text-3xl font-extrabold text-foreground">Activity & Mutation Logs</h1>
            <p className="mt-1 text-sm text-muted">
              Complete chronological audit trail of all content edits, setting updates, logins, and revocations.
            </p>
          </div>
          <button
            onClick={list.refetch}
            disabled={loading}
            className="inline-flex items-center gap-2 rounded-xl border-2 border-line bg-surface px-4 py-2 font-mono text-xs font-bold shadow-[2px_2px_0px_var(--shadow-color)] hover:translate-y-[-1px] transition-all self-start sm:self-auto cursor-pointer"
          >
            <RefreshCw className={`h-3.5 w-3.5 ${loading ? "animate-spin text-primary" : ""}`} />
            Refresh
          </button>
        </div>

        <ListToolbar
          searchInput={list.searchInput}
          onSearchChange={list.setSearchInput}
          searchPlaceholder="Search action, summary, user or entity..."
          from={list.from}
          to={list.to}
          onDateChange={list.setDate}
          filtersActive={list.filtersActive}
          onClear={list.clearFilters}
        >
          <Dropdown
            className="min-w-0 flex-1 @[748px]:flex-none"
            icon={ListFilter}
            ariaLabel="Filter by action"
            value={list.filters.action}
            options={actionOptions}
            onChange={(value) => list.setFilter("action", value)}
          />
          <Dropdown
            className="min-w-0 flex-1 @[748px]:flex-none"
            icon={ListFilter}
            ariaLabel="Filter by entity"
            value={list.filters.entity}
            options={entityOptions}
            onChange={(value) => list.setFilter("entity", value)}
          />
        </ListToolbar>

        {list.dateRangeInvalid && (
          <p role="alert" className="mt-3 font-mono text-xs text-accent-coral">
            The start date must not be after the end date.
          </p>
        )}

        {/* Logs Feed */}
        <div className="mt-6" aria-busy={loading}>
          {!data && loading ? (
            <div className="flex items-center justify-center p-12 text-muted font-mono text-xs">
              <Loader2 className="h-5 w-5 animate-spin mr-2 text-primary" />
              Loading activity logs...
            </div>
          ) : failed ? (
            <div
              role="alert"
              className="flex flex-col items-center gap-3 rounded-2xl border-2 border-line bg-surface p-8 text-center font-mono text-xs text-muted"
            >
              <CircleAlert className="h-5 w-5 text-accent-coral" aria-hidden="true" />
              Could not load the activity logs.
              <button
                type="button"
                onClick={list.refetch}
                className="cursor-pointer rounded-lg border-2 border-line bg-surface-2 px-3 py-1.5 font-bold text-foreground hover:bg-surface"
              >
                Try again
              </button>
            </div>
          ) : logs.length === 0 && !loading ? (
            <div className="flex flex-col items-center gap-3 rounded-2xl border-2 border-line bg-surface p-8 text-center font-mono text-xs text-muted">
              {list.filtersActive ? "No activity logs match these filters." : "No activity logs yet."}
              {list.filtersActive && (
                <button
                  type="button"
                  onClick={list.clearFilters}
                  className="cursor-pointer rounded-lg border-2 border-line bg-surface-2 px-3 py-1.5 font-bold text-foreground hover:bg-surface"
                >
                  Clear filters
                </button>
              )}
            </div>
          ) : (
            <div className={`space-y-3 transition-opacity ${loading ? "opacity-60" : ""}`}>
              {logs.map((log) => {
                const isAuth = log.action.includes("LOGIN") || log.action.includes("SESSION");
                const isDelete = log.action.includes("DELETE") || log.action.includes("REVOKE");
                const isUpdate = log.action.includes("UPDATE") || log.action.includes("STATUS");
                const details = parseDetails(log.detailsJson);
                const cvTag = cvLabelTag(log.action, details);
                const place = detailsPlace(details);
                const isExpanded = expandedId === log.id;

                let badgeColor = "border-primary bg-primary/10 text-primary";
                if (isAuth) badgeColor = "border-accent-mint bg-accent-mint/15 text-accent-mint";
                if (isDelete) badgeColor = "border-accent-coral bg-accent-coral/15 text-accent-coral";
                if (isUpdate) badgeColor = "border-accent-violet bg-accent-violet/15 text-accent-violet";

                return (
                  <div
                    key={log.id}
                    className="overflow-hidden rounded-xl border-2 border-line bg-surface shadow-[3px_3px_0px_var(--shadow-color)]"
                  >
                    <button
                      type="button"
                      onClick={() => toggle(log.id)}
                      aria-expanded={isExpanded}
                      className="flex w-full cursor-pointer flex-col justify-between gap-3 p-4 text-left transition-colors hover:bg-surface-2/40 sm:flex-row sm:items-start"
                    >
                      <span className="flex items-start gap-3">
                        <span className="mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-lg border-2 border-line bg-surface-2 text-muted">
                          <History className="h-4 w-4" />
                        </span>
                        <span className="block">
                          <span className="flex flex-wrap items-center gap-2">
                            <span
                              className={`inline-flex items-center rounded-md border px-2 py-0.5 font-mono text-[10px] font-bold ${badgeColor}`}
                            >
                              {log.action}
                            </span>
                            {cvTag && (
                              <span
                                className={`inline-flex items-center rounded-md border px-2 py-0.5 font-mono text-[10px] font-bold ${cvTag.className}`}
                              >
                                {cvTag.text}
                              </span>
                            )}
                            <span className="font-mono text-xs font-bold text-foreground">
                              {log.entityType} {log.entityId ? `#${log.entityId.slice(0, 8)}` : ""}
                            </span>
                            <span className="font-mono text-[11px] text-muted">by {log.userEmail || "System"}</span>
                          </span>
                          <span className="mt-1 block text-sm text-foreground">{log.summary}</span>
                          <span className="mt-1 flex flex-wrap gap-2 font-mono text-[10px] text-muted">
                            <span>IP: {log.ipAddress || "local"}</span>
                            {place && <span>• {place}</span>}
                            {log.deviceInfo && <span>• {log.deviceInfo}</span>}
                          </span>
                        </span>
                      </span>
                      <span className="flex shrink-0 items-center gap-2 sm:self-center">
                        <span className="font-mono text-[10px] text-muted">{new Date(log.timestamp).toLocaleString()}</span>
                        {isExpanded ? (
                          <ChevronDown className="h-4 w-4 text-muted" aria-hidden="true" />
                        ) : (
                          <ChevronRight className="h-4 w-4 text-muted" aria-hidden="true" />
                        )}
                      </span>
                    </button>

                    {isExpanded && (
                      <div className="border-t-2 border-line bg-surface-2/40 p-4">
                        <DetailList items={entryDetails(log, details)} />
                      </div>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>

        {data && totalCount > 0 && (
          <Pagination
            totalItems={totalCount}
            page={list.page}
            pageSize={list.pageSize}
            pageSizeOptions={PAGE_SIZES}
            disabled={loading}
            sizeLabel="Events per page"
            onPageChange={list.setPage}
            onPageSizeChange={list.setPageSize}
          />
        )}

        <LocationCredit />
      </div>
    </div>
  );
}

export function AdminActivityPage() {
  return (
    <Suspense fallback={null}>
      <ActivityContent />
    </Suspense>
  );
}
