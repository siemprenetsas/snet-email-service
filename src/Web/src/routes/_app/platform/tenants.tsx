import { useSuspenseQuery } from '@tanstack/react-query'
import { createFileRoute } from '@tanstack/react-router'
import { PageHeader } from '@/components/page-header'
import { Permissions, requirePermission } from '@/lib/permissions'
import { Can } from '@/modules/identity'
import {
  CreateTenantDialog,
  TenantsPagination,
  TenantsTable,
  plansQueryOptions,
  tenantsQueryOptions,
  tenantsSearchSchema,
} from '@/modules/tenants'

export const Route = createFileRoute('/_app/platform/tenants')({
  validateSearch: tenantsSearchSchema,
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.tenantsRead),
  loaderDeps: ({ search: { cursor } }) => ({ cursor }),
  loader: ({ context, deps }) =>
    Promise.all([
      context.queryClient.ensureQueryData(tenantsQueryOptions(deps)),
      context.queryClient.ensureQueryData(plansQueryOptions()),
    ]),
  component: TenantsPage,
})

function TenantsPage() {
  const deps = Route.useLoaderDeps()
  const { data } = useSuspenseQuery(tenantsQueryOptions(deps))

  return (
    <div className="space-y-6">
      <PageHeader
        title="Tenants"
        description="Organizaciones cliente de la plataforma."
        actions={
          <Can permission={Permissions.tenantsCreate}>
            <CreateTenantDialog />
          </Can>
        }
      />
      <TenantsTable tenants={data.items} />
      <TenantsPagination cursor={deps.cursor} nextCursor={data.nextCursor} />
    </div>
  )
}
