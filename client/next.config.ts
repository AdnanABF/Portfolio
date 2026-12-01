import type { NextConfig } from "next";

const apiBase = (process.env.INTERNAL_API_URL || "http://localhost:5065").replace(/\/$/, "");

const nextConfig: NextConfig = {
  /* config options here */
  cacheComponents: true,
  partialPrefetching: true,
  // Slim self-contained server for the Coolify Dockerfile.
  output: "standalone",
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
  // Pages that were removed. Their content is on the home page, and an old link or a search result should land there,
  // not on a 404. Project pages (/projects/<name>) are untouched: the source matches only the bare path.
  async redirects() {
    return [
      { source: "/projects", destination: "/#projects", permanent: true },
      { source: "/resume", destination: "/", permanent: true },
    ];
  },
  async rewrites() {
    return [
      {
        source: "/api/:path*",
        destination: `${apiBase}/api/:path*`,
      },
      {
        source: "/media/:path*",
        destination: `${apiBase}/api/media/:path*`,
      },
    ];
  },
};

export default nextConfig;
