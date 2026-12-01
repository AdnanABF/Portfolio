"use client";

import { Suspense, useState } from "react";
import Link from "next/link";
import { ArrowLeft, Bot, ChevronDown, ChevronRight, CircleAlert, Eye, ListFilter, Loader2, RefreshCw, Users } from "lucide-react";
import { DetailList, LocationCredit } from "@/components/admin/DetailList";
import { ListToolbar } from "@/components/admin/ListToolbar";
import { Pagination } from "@/components/admin/Pagination";
import { Dropdown } from "@/components/ui/Dropdown";
import { PAGE_SIZES, useAdminList } from "@/hooks/useAdminList";
import { getAdminVisits } from "@/lib/api-client";
import type { NameCount, VisitItem, VisitPage } from "@/lib/types";
import { deviceSummary, placeOf } from "@/lib/visitors";

const FILTER_KEYS = ["label"];
const LABELS = ["likely-human", "bot"];
const isValidLabel = (_key: string, value: string) => LABELS.includes(value);

const LABEL_OPTIONS = [
  { value: "", label: "People and bots" },
  { value: "likely-human", label: "People only" },
  { value: "bot", label: "Bots only" },
];

function StatCard({ title, value, icon: Icon, note }: { title: string; value: number | undefined; icon: typeof Eye; note: string }) {
  return (
    <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
      <div className="flex items-center justify-between text-muted">
        <span className="font-mono text-xs font-bold">{title}</span>
        <Icon className="h-4 w-4 text-primary" aria-hidden="true" />
      </div>
      <div className="mt-2 text-3xl font-extrabold text-foreground">{value ?? "—"}</div>
      <p className="mt-1 font-mono text-[11px] text-muted">{note}</p>
    </div>
  );
}

/** One "top" list with a bar per row, scaled to the largest count in it. */
function TopList({ title, rows, empty = "Nothing yet." }: { title: string; rows: NameCount[]; empty?: string }) {
  const max = Math.max(1, ...rows.map((r) => r.count));
  return (
    <div className="rounded-2xl border-2 border-line bg-surface p-4 shadow-[3px_3px_0px_var(--shadow-color)]">
      <h2 className="font-mono text-xs font-bold text-muted">{title}</h2>
      {rows.length === 0 ? (
        <p className="mt-3 font-mono text-xs text-muted">{empty}</p>
      ) : (
        <ul className="mt-3 space-y-2">
          {rows.map((row) => (
            <li key={row.name} className="text-xs">
              <div className="flex items-baseline justify-between gap-3">
                <span className="min-w-0 truncate text-foreground" title={row.name}>
                  {row.name}
                </span>
                <span className="shrink-0 font-mono font-bold text-foreground">{row.count}</span>
              </div>
              <div className="mt-1 h-1.5 rounded-full bg-surface-2">
                <div className="h-1.5 rounded-full bg-primary" style={{ width: `${(row.count / max) * 100}%` }} />
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function visitDetails(visit: VisitItem) {
  return [
    { label: "Time", value: new Date(visit.timestamp).toLocaleString(undefined, { dateStyle: "full", timeStyle: "medium" }) },
    { label: "Page", value: visit.path, mono: true },
    { label: "Came from", value: visit.referrer || "Not known (typed, bookmarked, or a page on this site)" },
    { label: "Label", value: visit.label === "bot" ? "Bot or crawler" : "Likely a person" },
    { label: "Country", value: visit.countryName || visit.countryCode || "Unknown" },
    { label: "Region", value: visit.region },
    { label: "City", value: visit.city },
    { label: "IP address", value: visit.ipAddress, mono: true },
    { label: "Device", value: visit.deviceType },
    { label: "Model", value: visit.deviceModel },
    { label: "Browser", value: [visit.browser, visit.browserVersion].filter(Boolean).join(" ") },
    { label: "System", value: visit.os },
    { label: "User-Agent", value: visit.userAgent, mono: true },
  ];
}

function VisitsContent() {
  const list = useAdminList<VisitPage>({
    filterKeys: FILTER_KEYS,
    isValidFilter: isValidLabel,
    fetchPage: (query) =>
      getAdminVisits({
        search: query.search,
        label: query.label as string | undefined,
        from: query.from,
        to: query.to,
        page: query.page,
        pageSize: query.pageSize,
      }),
  });

  // The expanded visit is reset whenever the filters or the page change.
  const [expanded, setExpanded] = useState<{ key: string; id: string | null }>({ key: list.queryKey, id: null });
  const expandedId = expanded.key === list.queryKey ? expanded.id : null;
  const toggle = (id: string) => setExpanded({ key: list.queryKey, id: expandedId === id ? null : id });

  const { data, loading, failed } = list;
  const visits = data?.items ?? [];
  const totalCount = data?.totalCount ?? 0;
  const summary = data?.summary;

  return (
    <div className="min-h-screen bg-background px-4 pb-16 pt-28 sm:px-8">
      <div className="mx-auto max-w-5xl">
        <Link
          href="/admin"
          className="mb-6 inline-flex items-center gap-1.5 font-mono text-xs font-bold text-muted hover:text-primary"
        >
          <ArrowLeft className="h-3.5 w-3.5" />
          <span>Back to Dashboard</span>
        </Link>

        <div className="flex flex-col gap-4 border-b-2 border-line pb-6 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <span className="font-mono text-xs font-bold text-primary">{"// SITE TRAFFIC"}</span>
            <h1 className="text-3xl font-extrabold text-foreground">Site Visits</h1>
            <p className="mt-1 text-sm text-muted">
              Every page opened on the public site, with where it came from and the visitor&apos;s place and device. Your own
              visits while signed in are not counted.
            </p>
          </div>
          <button
            onClick={list.refetch}
            disabled={loading}
            className="inline-flex cursor-pointer items-center gap-2 self-start rounded-xl border-2 border-line bg-surface px-4 py-2 font-mono text-xs font-bold shadow-[2px_2px_0px_var(--shadow-color)] transition-all hover:translate-y-[-1px] sm:self-auto"
          >
            <RefreshCw className={`h-3.5 w-3.5 ${loading ? "animate-spin text-primary" : ""}`} />
            Refresh
          </button>
        </div>

        <ListToolbar
          searchInput={list.searchInput}
          onSearchChange={list.setSearchInput}
          searchPlaceholder="Search page, place, device, browser or IP..."
          from={list.from}
          to={list.to}
          onDateChange={list.setDate}
          filtersActive={list.filtersActive}
          onClear={list.clearFilters}
        >
          <Dropdown
            className="min-w-0 flex-1 @[748px]:flex-none"
            icon={ListFilter}
            ariaLabel="Show people or bots"
            value={list.filters.label}
            options={LABEL_OPTIONS}
            onChange={(value) => list.setFilter("label", value)}
          />
        </ListToolbar>

        {list.dateRangeInvalid && (
          <p role="alert" className="mt-3 font-mono text-xs text-accent-coral">
            The start date must not be after the end date.
          </p>
        )}

        {/* Totals follow the dates and search; the people/bots filter only narrows the list. */}
        <div className="mt-6 grid grid-cols-1 gap-4 sm:grid-cols-3">
          <StatCard title="PAGE VIEWS" value={summary?.humanViews} icon={Eye} note="By people" />
          <StatCard title="VISITORS" value={summary?.uniqueVisitors} icon={Users} note="Same address and browser count once" />
          <StatCard title="BOT VIEWS" value={summary?.botViews} icon={Bot} note="Crawlers and tools that ran the page" />
        </div>

        {summary && (
          <div className="mt-4 grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-3">
            <TopList title="TOP PAGES" rows={summary.topPages} />
            <TopList title="COUNTRIES" rows={summary.topCountries} />
            <TopList title="CAME FROM" rows={summary.topReferrers} empty="No outside links yet." />
            <TopList title="DEVICES" rows={summary.devices} />
            <TopList title="BROWSERS" rows={summary.browsers} />
          </div>
        )}

        <div className="mt-8" aria-busy={loading}>
          {!data && loading ? (
            <div className="flex items-center justify-center p-12 font-mono text-xs text-muted">
              <Loader2 className="mr-2 h-5 w-5 animate-spin text-primary" />
              Loading site visits...
            </div>
          ) : failed ? (
            <div
              role="alert"
              className="flex flex-col items-center gap-3 rounded-2xl border-2 border-line bg-surface p-8 text-center font-mono text-xs text-muted"
            >
              <CircleAlert className="h-5 w-5 text-accent-coral" aria-hidden="true" />
              Could not load the site visits.
              <button
                type="button"
                onClick={list.refetch}
                className="cursor-pointer rounded-lg border-2 border-line bg-surface-2 px-3 py-1.5 font-bold text-foreground hover:bg-surface"
              >
                Try again
              </button>
            </div>
          ) : visits.length === 0 && !loading ? (
            <div className="flex flex-col items-center gap-3 rounded-2xl border-2 border-line bg-surface p-8 text-center font-mono text-xs text-muted">
              {list.filtersActive ? "No visits match these filters." : "No visits yet."}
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
              {visits.map((visit) => {
                const isBot = visit.label === "bot";
                const isExpanded = expandedId === visit.id;
                const place = placeOf(visit.city, visit.region, visit.countryName);
                const device = deviceSummary(visit);

                return (
                  <div
                    key={visit.id}
                    className="overflow-hidden rounded-xl border-2 border-line bg-surface shadow-[3px_3px_0px_var(--shadow-color)]"
                  >
                    <button
                      type="button"
                      onClick={() => toggle(visit.id)}
                      aria-expanded={isExpanded}
                      className="flex w-full cursor-pointer flex-col justify-between gap-3 p-4 text-left transition-colors hover:bg-surface-2/40 sm:flex-row sm:items-start"
                    >
                      <span className="block min-w-0">
                        <span className="flex flex-wrap items-center gap-2">
                          <span
                            className={`inline-flex items-center rounded-md border px-2 py-0.5 font-mono text-[10px] font-bold ${
                              isBot
                                ? "border-accent-coral bg-accent-coral/15 text-accent-coral"
                                : "border-accent-mint bg-accent-mint/15 text-accent-mint"
                            }`}
                          >
                            {isBot ? "BOT" : "PERSON"}
                          </span>
                          <span className="break-all font-mono text-xs font-bold text-foreground">{visit.path}</span>
                        </span>
                        <span className="mt-1 flex flex-wrap gap-2 font-mono text-[10px] text-muted">
                          <span>{place || "Unknown place"}</span>
                          {device && <span>• {device}</span>}
                          {visit.deviceType && <span>• {visit.deviceType}</span>}
                        </span>
                      </span>
                      <span className="flex shrink-0 items-center gap-2 sm:self-center">
                        <span className="font-mono text-[10px] text-muted">{new Date(visit.timestamp).toLocaleString()}</span>
                        {isExpanded ? (
                          <ChevronDown className="h-4 w-4 text-muted" aria-hidden="true" />
                        ) : (
                          <ChevronRight className="h-4 w-4 text-muted" aria-hidden="true" />
                        )}
                      </span>
                    </button>

                    {isExpanded && (
                      <div className="border-t-2 border-line bg-surface-2/40 p-4">
                        <DetailList items={visitDetails(visit)} />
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
            sizeLabel="Visits per page"
            onPageChange={list.setPage}
            onPageSizeChange={list.setPageSize}
          />
        )}

        <LocationCredit />
      </div>
    </div>
  );
}

export function AdminVisitsPage() {
  return (
    <Suspense fallback={null}>
      <VisitsContent />
    </Suspense>
  );
}
