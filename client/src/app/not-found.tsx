import type { Metadata } from "next";
import { StatusLink, StatusPage } from "@/components/site/StatusPage";

export const metadata: Metadata = {
  title: "Page not found | Adnan Bin Farook",
};

/** Any address the site does not have, and any project that does not exist or is not published. */
export default function NotFound() {
  return (
    <StatusPage code="404" title="This page does not exist" message="The address may be mistyped, or the page was moved or removed.">
      <StatusLink href="/">Back to the home page</StatusLink>
      <StatusLink href="/#projects" secondary>
        See the projects
      </StatusLink>
    </StatusPage>
  );
}
