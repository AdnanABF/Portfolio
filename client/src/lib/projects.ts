import { cacheLife, cacheTag } from "next/cache";
import { apiOrigin } from "./api-origin";
import { mapProjects, type ApiProject } from "./api-client";
import { SITE_CONTENT_TAG } from "./site-content";
import type { ProjectItem } from "./types";

/**
 * One published project, read on the server for its own page (/projects/<slug>).
 *
 * The server must call the API at its real address (apiOrigin). A relative address such as /api/projects/x only works
 * in the browser; on the server it always fails, which is why these pages used to show "not found" for every project.
 *
 * Kept like the home page lists: shares their cache tag, so saving a project in the admin hub refreshes this too.
 * Returns null when there is no such published project (the page shows 404). Any other failure, such as the API being
 * down, is thrown so the page shows the error page instead of claiming the project does not exist.
 */
export async function getPublishedProject(slug: string): Promise<ProjectItem | null> {
  "use cache";
  cacheTag(SITE_CONTENT_TAG);
  cacheLife({ stale: 300, revalidate: 60, expire: 3600 });

  // The slug becomes part of the API address, so only accept the shape project slugs have.
  const key = slug.toLowerCase();
  if (!/^[a-z0-9-]{1,100}$/.test(key)) return null;

  const res = await fetch(`${apiOrigin()}/api/projects/${key}`, { signal: AbortSignal.timeout(4000) });
  if (res.status === 404) return null;
  if (!res.ok) throw new Error(`The project could not be loaded (HTTP ${res.status}).`);

  const [project] = mapProjects([(await res.json()) as ApiProject]);
  return project;
}
