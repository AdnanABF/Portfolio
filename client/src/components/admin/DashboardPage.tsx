"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import {
  Activity,
  AlertTriangle,
  ArrowRight,
  Download,
  Eye,
  FolderGit2,
  Inbox,
  Loader2,
  ShieldCheck,
  UserCheck,
  Users,
} from "lucide-react";
import { getAdminAnalytics } from "@/lib/api-client";
import { useAdmin } from "@/components/admin/AdminContext";

interface AnalyticsData {
  totalPageViews?: number;
  totalCvDownloads?: number;
  cvDownloadsLikelyHuman?: number;
  cvDownloadsUnsure?: number;
  cvDownloadsBot?: number;
  totalInquiries?: number;
  unreadInquiries?: number;
  activeSessionsCount?: number;
  totalUsers?: number;
  usersLoggedInLast30Days?: number;
}

export function AdminDashboardPage() {
  const { user, isAdmin, isSuperAdmin, isLoading: authLoading } = useAdmin();
  const [analytics, setAnalytics] = useState<AnalyticsData | null>(null);
  const router = useRouter();

  useEffect(() => {
    if (!authLoading && (!isAdmin || !user)) {
      router.push("/login?from=%2Fadmin");
      return;
    }

    let isMounted = true;
    getAdminAnalytics().then((data) => {
      if (isMounted) setAnalytics(data);
    });

    return () => {
      isMounted = false;
    };
  }, [authLoading, isAdmin, user, router]);

  if (authLoading) {
    return (
      <div className="flex min-h-screen items-center justify-center bg-background px-4">
        <div className="flex flex-col items-center gap-3 font-mono text-xs text-muted">
          <Loader2 className="h-6 w-6 animate-spin text-primary" />
          <span>Loading admin dashboard...</span>
        </div>
      </div>
    );
  }

  return (
    <div className="min-h-screen bg-background pt-28 pb-16 px-4 sm:px-8">
      <div className="mx-auto max-w-6xl">
        <div className="border-b-2 border-line pb-6">
          <div className="flex items-center gap-2 font-mono text-xs font-bold text-primary">
            <ShieldCheck className="h-4 w-4" />
            <span>{isSuperAdmin ? "SUPER ADMIN" : "ADMIN"} CMS & OBSERVABILITY</span>
          </div>
          <h1 className="mt-1 text-3xl font-extrabold text-foreground">
            Welcome back, {user?.fullName || "Adnan"}
          </h1>
        </div>

        {/* Metrics Grid */}
        <div className="mt-8 grid grid-cols-2 md:grid-cols-3 lg:grid-cols-6 gap-4">
          <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
            <div className="flex items-center justify-between text-muted">
              <span className="font-mono text-xs font-bold">TOTAL VISITS</span>
              <Eye className="h-4 w-4 text-primary" />
            </div>
            <div className="mt-2 text-3xl font-extrabold text-foreground">
              {analytics?.totalPageViews ?? "—"}
            </div>
            {/* Page views by people; bots and the owner's own views are left out. */}
            <Link
              href="/admin/visits"
              className="mt-1 block font-mono text-[11px] font-bold text-muted hover:text-primary hover:underline"
            >
              See all visits
            </Link>
          </div>

          <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
            <div className="flex items-center justify-between text-muted">
              <span className="font-mono text-xs font-bold">CV DOWNLOADS</span>
              <Download className="h-4 w-4 text-secondary" />
            </div>
            <div className="mt-2 text-3xl font-extrabold text-foreground">
              {analytics?.totalCvDownloads ?? "—"}
            </div>
            {/* The total leaves bots out; the split shows how sure the API is about the rest. */}
            {typeof analytics?.cvDownloadsBot === "number" && (
              <Link
                href="/admin/activity?q=CV_DOWNLOAD"
                className="mt-1 block font-mono text-[11px] font-bold text-muted hover:text-primary hover:underline"
              >
                {analytics.cvDownloadsLikelyHuman ?? 0} human · {analytics.cvDownloadsUnsure ?? 0} unsure ·{" "}
                {analytics.cvDownloadsBot} bots
              </Link>
            )}
          </div>

          <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
            <div className="flex items-center justify-between text-muted">
              <span className="font-mono text-xs font-bold">INBOX LEADS</span>
              <Inbox className="h-4 w-4 text-accent-yellow" />
            </div>
            <div className="mt-2 text-3xl font-extrabold text-foreground">
              {analytics?.totalInquiries ?? "—"}
            </div>
            {typeof analytics?.unreadInquiries === "number" && (
              <Link
                href="/admin/inbox?status=unread"
                className="mt-1 inline-block font-mono text-[11px] font-bold text-primary hover:underline"
              >
                {analytics.unreadInquiries} unread
              </Link>
            )}
          </div>

          <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
            <div className="flex items-center justify-between text-muted">
              <span className="font-mono text-xs font-bold">ACTIVE SESSIONS</span>
              <Users className="h-4 w-4 text-accent-coral" />
            </div>
            <div className="mt-2 text-3xl font-extrabold text-foreground">
              {analytics?.activeSessionsCount ?? "1"}
            </div>
          </div>

          <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
            <div className="flex items-center justify-between text-muted">
              <span className="font-mono text-xs font-bold">TOTAL USERS</span>
              <Users className="h-4 w-4 text-primary" />
            </div>
            <div className="mt-2 text-3xl font-extrabold text-foreground">
              {analytics?.totalUsers ?? "—"}
            </div>
          </div>

          <div className="rounded-2xl border-3 border-line bg-surface p-5 shadow-[4px_4px_0px_var(--shadow-color)]">
            <div className="flex items-center justify-between text-muted">
              <span className="font-mono text-xs font-bold">USERS · 30 DAYS</span>
              <UserCheck className="h-4 w-4 text-accent-mint" />
            </div>
            <div className="mt-2 text-3xl font-extrabold text-foreground">
              {analytics?.usersLoggedInLast30Days ?? "—"}
            </div>
            <span className="mt-1 inline-block font-mono text-[11px] text-muted">signed in</span>
          </div>
        </div>

        {/* Quick Navigation Panels */}
        <div className="mt-8 grid grid-cols-1 md:grid-cols-3 gap-6">
          {/* Panel 1: Home page editor */}
          <div className="rounded-2xl border-3 border-line bg-surface p-6 shadow-[4px_4px_0px_var(--shadow-color)] flex flex-col justify-between">
            <div>
              <div className="flex items-center gap-2 text-primary font-mono text-xs font-bold">
                <FolderGit2 className="h-4 w-4" />
                <span>HOME PAGE</span>
              </div>
              <h3 className="mt-2 text-xl font-bold text-foreground">Public Website Content</h3>
              <p className="mt-2 text-xs text-muted leading-relaxed">
                Edit everything on the home page: photo, CV, titles, links, availability, location, About, projects, experience and skills. Preview as you type, then publish.
              </p>
            </div>
            <Link
              href="/admin/homepage"
              className="mt-6 flex items-center justify-between rounded-xl border-2 border-line bg-surface-2 px-4 py-2.5 font-mono text-xs font-bold text-foreground shadow-[2px_2px_0px_var(--shadow-color)] hover:-translate-y-0.5 transition-all"
            >
              <span>Open the editor</span>
              <span>→</span>
            </Link>
          </div>

          {/* Panel 2: Members (owner) or the admin's own account */}
          <div className="rounded-2xl border-3 border-line bg-surface p-6 shadow-[4px_4px_0px_var(--shadow-color)] flex flex-col justify-between">
            <div>
              <div className="flex items-center gap-2 text-accent-coral font-mono text-xs font-bold">
                <Users className="h-4 w-4" />
                <span>GOVERNANCE</span>
              </div>
              <h3 className="mt-2 text-xl font-bold text-foreground">{isSuperAdmin ? "Members & Sessions" : "Your Account"}</h3>
              <p className="mt-2 text-xs text-muted leading-relaxed">
                {isSuperAdmin
                  ? "Add and manage members, see who signed in and from which device, and sign devices out remotely."
                  : "Change your name and password, and see or sign out the devices you are signed in on."}
              </p>
            </div>
            <Link
              href={isSuperAdmin ? "/admin/members" : "/account"}
              className="mt-6 flex items-center justify-between rounded-xl border-2 border-line bg-surface-2 px-4 py-2.5 font-mono text-xs font-bold text-foreground shadow-[2px_2px_0px_var(--shadow-color)] hover:-translate-y-0.5 transition-all"
            >
              <span>{isSuperAdmin ? "Manage Members" : "Open My Account"}</span>
              <ArrowRight className="h-4 w-4" />
            </Link>
          </div>

          {/* Panel 3: Observability & Logs */}
          <div className="rounded-2xl border-3 border-line bg-surface p-6 shadow-[4px_4px_0px_var(--shadow-color)] flex flex-col justify-between">
            <div>
              <div className="flex items-center gap-2 text-secondary font-mono text-xs font-bold">
                <Activity className="h-4 w-4" />
                <span>OBSERVABILITY</span>
              </div>
              <h3 className="mt-2 text-xl font-bold text-foreground">Activity, Visits & System Logs</h3>
              <p className="mt-2 text-xs text-muted leading-relaxed">
                Inspect audit trail records of recent changes, see who visits the site, and monitor real-time Serilog
                exception logs stored in PostgreSQL.
              </p>
            </div>
            <div className="mt-6 flex gap-2">
              <Link
                href="/admin/activity"
                className="flex-1 flex items-center justify-center gap-1 rounded-xl border-2 border-line bg-surface-2 py-2 font-mono text-xs font-bold text-foreground hover:bg-cream"
              >
                <span>Activity</span>
              </Link>
              <Link
                href="/admin/visits"
                className="flex-1 flex items-center justify-center gap-1 rounded-xl border-2 border-line bg-surface-2 py-2 font-mono text-xs font-bold text-foreground hover:bg-cream"
              >
                <span>Visits</span>
              </Link>
              <Link
                href="/admin/system-logs"
                className="flex-1 flex items-center justify-center gap-1 rounded-xl border-2 border-line bg-surface-2 py-2 font-mono text-xs font-bold text-foreground hover:bg-cream"
              >
                <AlertTriangle className="h-3 w-3 text-accent-coral" />
                <span>Errors</span>
              </Link>
            </div>
          </div>
        </div>

        {/* Contact Leads Quick Box */}
        <div className="mt-8 rounded-2xl border-3 border-line bg-surface p-6 shadow-[4px_4px_0px_var(--shadow-color)] flex items-center justify-between">
          <div className="flex items-center gap-4">
            <div className="flex h-12 w-12 items-center justify-center rounded-xl border-2 border-line bg-surface-2 text-accent-yellow">
              <Inbox className="h-6 w-6" />
            </div>
            <div>
              <h4 className="text-base font-bold text-foreground">Contact Inquiries Inbox</h4>
              <p className="font-mono text-xs text-muted">Search, filter, and manage client inquiries and repo requests.</p>
            </div>
          </div>
          <Link
            href="/admin/inbox"
            className="rounded-xl border-2 border-line bg-surface-2 px-4 py-2 font-mono text-xs font-bold text-foreground hover:bg-cream shadow-[2px_2px_0px_var(--shadow-color)]"
          >
            Open Inbox →
          </Link>
        </div>
      </div>
    </div>
  );
}
