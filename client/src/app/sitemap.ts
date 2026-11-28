import type { MetadataRoute } from "next";
import { getHomepageLists } from "@/lib/site-content";
import { IS_PRODUCTION_SITE, SITE_URL } from "@/lib/site";

export default async function sitemap(): Promise<MetadataRoute.Sitemap> {
  // Staging and other addresses are not listed for search engines.
  if (!IS_PRODUCTION_SITE) return [];

  const now = new Date();
  // Read on the server at the API's real address (the published projects only), like the home page.
  const { projects } = await getHomepageLists();

  return [
    { url: `${SITE_URL}/`, lastModified: now, changeFrequency: "monthly", priority: 1 },
    { url: `${SITE_URL}/projects`, lastModified: now, changeFrequency: "monthly", priority: 0.8 },
    ...projects.map(
      (project): MetadataRoute.Sitemap[number] => ({
        url: `${SITE_URL}/projects/${project.slug}`,
        lastModified: now,
        changeFrequency: "monthly",
        priority: 0.7,
      }),
    ),
  ];
}
