import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { PageHeader } from '@/components/page-header'
import { TenantPicker, useSession, useSwitchTenant } from '@/modules/identity'

export const Route = createFileRoute('/_app/select-tenant')({
  component: SelectTenantPage,
})

function SelectTenantPage() {
  const session = useSession()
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
          if (await switchTo(tenantId)) await navigate({ to: '/' })
        }}
      />
    </div>
  )
}
