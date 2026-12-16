import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { PageHeader } from '@/components/page-header'
import { Permissions, requirePermission } from '@/lib/permissions'
import { Can } from '@/modules/identity'
import {
  CreateTemplateDialog,
  TemplatesPagination,
  TemplatesTable,
  TemplatesToolbar,
  templatesQueryOptions,
  templatesSearchSchema,
} from '@/modules/templates'

export const Route = createFileRoute('/_app/templates/')({
  validateSearch: templatesSearchSchema,
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.templatesRead),
  loaderDeps: ({ search: { q, status, cursor } }) => ({ q, status, cursor }),
  loader: ({ context, deps }) =>
    context.queryClient.ensureQueryData(templatesQueryOptions(deps)),
  component: TemplatesPage,
})

function TemplatesPage() {
  const search = Route.useLoaderDeps()
  const { data } = useSuspenseQuery(templatesQueryOptions(search))

  return (
    <div className="space-y-6">
      <PageHeader
        title="Plantillas"
        description="Contenido de los correos, con variables Liquid y versiones publicadas."
        actions={
          <Can permission={Permissions.templatesWrite}>
            <CreateTemplateDialog />
          </Can>
        }
      />
      <TemplatesToolbar search={search} />
      <TemplatesTable
        templates={data.items}
        filtered={Boolean(search.q) || Boolean(search.status)}
      />
      <TemplatesPagination search={search} nextCursor={data.nextCursor} />
    </div>
  )
}
