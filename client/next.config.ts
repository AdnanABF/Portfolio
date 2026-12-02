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
  // Asks Chrome and Edge to send the phone model and the real system version (Windows 11, Android 14) with later
  // requests to this site, including page views and CV downloads that pass through to the API. Other browsers ignore it.
  async headers() {
    return [
      {
        source: "/:path*",
        headers: [{ key: "Accept-CH", value: "Sec-CH-UA-Model, Sec-CH-UA-Platform-Version" }],
      },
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
