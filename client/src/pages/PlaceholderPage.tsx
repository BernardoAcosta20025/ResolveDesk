interface PlaceholderPageProps {
  viewCode: string;
  title: string;
  description: string;
  sprintBadge: string;
}

export function PlaceholderPage({
  viewCode,
  title,
  description,
  sprintBadge,
}: PlaceholderPageProps) {
  return (
    <div className="mx-auto flex w-full max-w-4xl flex-col gap-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2.5">
          <span className="rounded-sm border border-border-subtle bg-surface px-2 py-0.5 font-mono text-mono-sm tabular-nums text-primary">
            {viewCode}
          </span>
          <h1 className="text-headline-lg-mobile text-on-surface lg:text-headline-lg">
            {title}
          </h1>
        </div>

        <span className="inline-flex items-center rounded-full border border-border-light bg-primary-soft px-3 py-1 text-label-md text-on-primary-soft">
          {sprintBadge}
        </span>
      </div>

      <section className="rounded-default border border-border-subtle bg-surface p-6">
        <p className="text-body-md text-on-surface">{description}</p>
        <p className="mt-2 text-body-sm text-on-surface-muted">
          Esta ruta está integrada dentro del Layout Maestro y protegida por RBAC. Su
          funcionalidad operativa completa se implementará en el Sprint 4.
        </p>
      </section>
    </div>
  );
}
