import { NextResponse } from "next/server";
import type { NextRequest } from "next/server";
import { apiOrigin } from "@/lib/api-origin";

// Next.js 16 calls this convention "proxy" (it was "middleware"). It runs before every /admin request, before the
// "no access" page (/not-authorized), which only a signed-in visitor should see, and before each project page, to give
// a missing project a real 404 status.
//
// A session cookie only proves that a cookie exists. It can be expired or revoked on the server, and a
// logged-out browser can still hold an old one. So for /admin pages the proxy asks the API whether the
// session is real and redirects to the login page when it is not, before any admin page is sent.
// The API still enforces authorisation on every data request; this check only keeps logged-out users
// from seeing the admin pages.

const SESSION_COOKIES = ["portfolio_session", "__Host-portfolio_session"];

type SessionCheck = "admin" | "not-admin" | "signed-out" | "unknown";

async function checkSession(cookieHeader: string): Promise<SessionCheck> {
  try {
    const res = await fetch(`${apiOrigin()}/api/auth/me`, {
      headers: { cookie: cookieHeader },
      signal: AbortSignal.timeout(8000),
    });
    // Only the API saying "not signed in" counts as signed out; 403 is a signed-in visitor who is not allowed.
    if (res.status === 401) return "signed-out";
    if (res.status === 403) return "not-admin";
    // A slow or failing API says nothing about the session (a busy server must not log the owner out).
    if (!res.ok) return "unknown";

    const me = await res.json();
    return Boolean(me?.isAdmin) || me?.role === "Admin" || me?.role === "SuperAdmin" ? "admin" : "not-admin";
  } catch {
    return "unknown";
  }
}

/**
 * Whether /projects/<slug> has no published project behind it. With Cache Components a page starts sending (status
 * 200) before it can look the project up, so only a check here can give a missing project a real 404 status.
 * Anything other than the API's clear "not found" counts as "not missing": the page then loads as usual and shows
 * the error page if the API is down.
 */
async function projectIsMissing(slug: string): Promise<boolean> {
  if (!/^[a-z0-9-]{1,100}$/i.test(slug)) return true;
  try {
    const res = await fetch(`${apiOrigin()}/api/projects/${slug.toLowerCase()}`, { signal: AbortSignal.timeout(3000) });
    return res.status === 404;
  } catch {
    return false;
  }
}

export async function proxy(request: NextRequest) {
  const { pathname, search } = request.nextUrl;

  // A project page: send a missing project to an address with no page, which Next.js answers with the site's
  // "not found" page and a real 404 status. The visitor still sees the address they asked for.
  if (pathname.startsWith("/projects/")) {
    let slug = "";
    try {
      slug = decodeURIComponent(pathname.slice("/projects/".length));
    } catch {
      // A malformed address (for example a stray "%") cannot be a project.
    }
    return (await projectIsMissing(slug))
      ? NextResponse.rewrite(new URL("/_project-not-found", request.url))
      : NextResponse.next();
  }

  // There is one sign-in page for everyone, /login. The old admin address just points there.
  if (pathname === "/admin/login") {
    return NextResponse.redirect(new URL("/login", request.url));
  }

  // The "no access" page is only for someone who is signed in (it says so); anyone else is sent to sign in.
  const isNoAccessPage = pathname === "/not-authorized";

  const toLogin = (reason?: "session-ended") => {
    const loginUrl = new URL("/login", request.url);
    // A cookie that the API no longer accepts means the session ended; the sign-in page says so.
    if (reason) loginUrl.searchParams.set("reason", reason);
    // Keep the page (and its filters) so signing in lands the admin back where they were. The "no access" page is
    // not worth coming back to, so signing in from there goes to the usual place instead.
    if (!isNoAccessPage) loginUrl.searchParams.set("from", `${pathname}${search}`);
    return NextResponse.redirect(loginUrl);
  };

  const hasSessionCookie = SESSION_COOKIES.some((name) => request.cookies.has(name));
  if (!hasSessionCookie) {
    return toLogin();
  }

  // Forward the browser's cookies so the API can recognise the session.
  // When the API could not be asked, let the request through: the admin pages show only a loading screen until the
  // browser confirms the session, and the API still checks every data request.
  const session = await checkSession(request.headers.get("cookie") ?? "");
  if (session === "signed-out") return toLogin("session-ended");
  if (isNoAccessPage) return NextResponse.next();
  // Signed in, but not allowed: signing in again cannot help, so show the "no access" page at the same address.
  if (session === "not-admin") return NextResponse.rewrite(new URL("/not-authorized", request.url));
  return NextResponse.next();
}

export const config = {
  matcher: ["/admin/:path*", "/not-authorized", "/projects/:slug"],
};
