import { Suspense } from "react";
import type { Metadata } from "next";
import { ExternalLink, FolderGit2, Lock } from "lucide-react";
import Link from "next/link";
import { notFound } from "next/navigation";
import { Badge } from "@/components/ui/Badge";
import { LinkButton } from "@/components/ui/Button";
import { Card } from "@/components/ui/Card";
import { ProjectCover, ownImageOf } from "@/components/sections/ProjectCover";
import { ProjectDetails } from "@/components/sections/ProjectDetails";
import { safeHref } from "@/lib/links";
import { splitBadge } from "@/lib/project-details";
import { getPublishedProject } from "@/lib/projects";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ slug: string }>;
}): Promise<Metadata> {
  const { slug } = await params;
  const project = await getPublishedProject(slug);
  if (!project) return { title: "Page not found | Adnan Bin Farook" };
  return {
    title: `${project.title} | Adnan Bin Farook`,
    description: project.description,
    alternates: { canonical: `/projects/${project.slug}` },
    openGraph: {
      title: `${project.title} | Adnan Bin Farook`,
      description: project.description,
      url: `/projects/${project.slug}`,
      images: [{ url: ownImageOf(project) ?? "/og-image.png" }],
    },
  };
}

async function ProjectDetailContent({
  params,
}: {
  params: Promise<{ slug: string }>;
}) {
  const { slug } = await params;
  const project = await getPublishedProject(slug);
  if (!project) notFound();
  const githubUrl = safeHref(project.githubUrl);
  const liveUrl = safeHref(project.liveUrl);
  // The badge line is shown above the title, so only the rest of the text goes in the body.
  const { body } = splitBadge(project.details);

  return (
    <article className="mx-auto max-w-4xl px-6 pt-28 pb-16 md:px-12">
      <Link
        href="/#projects"
        className="mb-6 inline-flex items-center gap-2 font-mono text-sm text-muted transition-colors hover:text-primary"
      >
        ← All projects
      </Link>

      <div className="relative mb-8 overflow-hidden rounded-2xl border border-line">
        <ProjectCover project={project} priority className="aspect-[1200/630]" />
      </div>

      <div className="mb-3 flex flex-wrap items-center gap-x-3 gap-y-2 font-mono text-sm text-primary">
        <FolderGit2 size={16} />
        Case study
        {project.isPrivate && (
          <span className="inline-flex items-center gap-1">
            <Lock size={12} /> Private repo
          </span>
        )}
        {project.badge ? (
          <span className="rounded-full border-2 border-line bg-accent-mint px-3 py-0.5 text-[11px] font-bold text-neutral-950">{project.badge}</span>
        ) : null}
      </div>

      <h1 className="mb-4 text-3xl font-black tracking-tight text-foreground md:text-5xl">
        {project.title}
      </h1>

      <p className="mb-6 max-w-2xl text-lg leading-relaxed text-muted">
        {project.description}
      </p>

      {body ? (
        <div className="mb-8">
          <ProjectDetails markdown={body} />
        </div>
      ) : null}

      <Card className="mb-8 p-6">
        <h2 className="mb-4 font-mono text-sm text-muted">Tech stack</h2>
        <div className="flex flex-wrap gap-2">
          {project.techStack.map((tech) => (
            <Badge key={tech}>{tech}</Badge>
          ))}
        </div>
      </Card>

      <div className="flex flex-col gap-3 sm:flex-row">
        {githubUrl && !project.isPrivate && (
          <LinkButton
            href={githubUrl}
            target="_blank"
            rel="noopener noreferrer"
          >
            <FolderGit2 size={18} /> View Code
          </LinkButton>
        )}
        {githubUrl && project.isPrivate && (
          <LinkButton href={`/?request=${project.slug}#contact`}>
            <Lock size={18} /> Request Access
          </LinkButton>
        )}
        {liveUrl && (
          <LinkButton
            href={liveUrl}
            variant="secondary"
            target="_blank"
            rel="noopener noreferrer"
          >
            Live Demo <ExternalLink size={18} />
          </LinkButton>
        )}
      </div>

    </article>
  );
}

export default function ProjectDetailPage({
  params,
}: {
  params: Promise<{ slug: string }>;
}) {
  return (
    <Suspense
      fallback={
        <div className="mx-auto max-w-4xl px-6 pt-28 pb-16 md:px-12">
          <div className="h-64 animate-pulse rounded-2xl border border-line bg-surface/50" />
        </div>
      }
    >
      <ProjectDetailContent params={params} />
    </Suspense>
  );
}
