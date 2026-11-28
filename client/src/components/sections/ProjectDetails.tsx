import Markdown, { type Components } from "react-markdown";
import { opensNewTab, safeHref } from "@/lib/links";

/**
 * A project's details text (Markdown from the admin hub) on its own page.
 *
 * Only plain Markdown is shown: raw HTML in the text is dropped, images are not shown (pictures are uploaded as the
 * project image instead), and a link is only kept when its address passes the same check as every other link on the
 * site, so the text can never run script or load something from another site.
 */
const components: Components = {
  a({ href, children }) {
    const url = safeHref(href);
    if (!url) return <>{children}</>;
    return (
      <a href={url} {...(opensNewTab(url) ? { target: "_blank", rel: "noopener noreferrer" } : {})}>
        {children}
      </a>
    );
  },
  img: () => null,
};

export function ProjectDetails({ markdown }: { markdown: string }) {
  return (
    <div className="markdown-body">
      <Markdown skipHtml components={components}>
        {markdown}
      </Markdown>
    </div>
  );
}
