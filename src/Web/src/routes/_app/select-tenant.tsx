import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { z } from 'zod'
import { safeRedirect } from '@/lib/permissions'
import { PageHeader } from '@/components/page-header'
import { TenantPicker, useSession, useSwitchTenant } from '@/modules/identity'

export const Route = createFileRoute('/_app/select-tenant')({
  validateSearch: z.object({
    redirect: z.string().optional().catch(undefined),
  }),
  component: SelectTenantPage,
})

function SelectTenantPage() {
  const session = useSession()
  const { redirect } = Route.useSearch()
  const navigate = useNavigate()
  const { switchTo, isPending } = useSwitchTenant()

  return (
    <div className="space-y-6">
      <PageHeader
        title="Elige un tenant"
        description="Perteneces a varios tenants. Elige con cuál vas a trabajar."
      />
      <TenantPicker
        memberships={session.memberships}
        disabled={isPending}
        onPick={async (tenantId) => {
          if (await switchTo(tenantId))
            await navigate({ href: safeRedirect(redirect) })
        }}
      />
    </div>
  )
}
