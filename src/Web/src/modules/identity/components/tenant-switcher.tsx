import { useNavigate } from '@tanstack/react-router'
import { Building2, Check, ChevronsUpDown } from 'lucide-react'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import {
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
} from '@/components/ui/sidebar'
import { useSession } from '../hooks/session'
import { useSwitchTenant } from '../hooks/use-switch-tenant'
import { roleLabels } from '../schemas'

// Tenant activo en la cabecera del sidebar. Con varias membresías permite cambiar de tenant.
export function TenantSwitcher() {
  const session = useSession()
  const navigate = useNavigate()
  const { switchTo, isPending } = useSwitchTenant()

  const current = session.impersonation
    ? { name: session.impersonation.tenantName, detail: 'Suplantación' }
    : session.tenant
      ? {
          name: session.tenant.name,
          detail: roleLabels[session.tenant.role] ?? session.tenant.role,
        }
      : {
          name: 'Plataforma',
          detail: session.user?.isPlatformAdmin
            ? 'Administración'
            : 'Sin tenant',
        }

  const canSwitch = !session.impersonation && session.memberships.length > 0

  const trigger = (
    <SidebarMenuButton
      size="lg"
      disabled={isPending}
      aria-label={`Tenant activo: ${current.name}`}
    >
      <div className="bg-sidebar-primary text-sidebar-primary-foreground flex size-8 items-center justify-center rounded-md">
        <Building2 className="size-4" aria-hidden />
      </div>
      <div className="grid flex-1 text-left text-sm leading-tight">
        <span className="truncate font-semibold">{current.name}</span>
        <span className="text-muted-foreground truncate text-xs">
          {current.detail}
        </span>
      </div>
      {canSwitch && <ChevronsUpDown className="ml-auto" aria-hidden />}
    </SidebarMenuButton>
  )

  return (
    <SidebarMenu>
      <SidebarMenuItem>
        {canSwitch ? (
          <DropdownMenu>
            <DropdownMenuTrigger asChild>{trigger}</DropdownMenuTrigger>
            <DropdownMenuContent align="start" className="min-w-56">
              <DropdownMenuLabel className="text-muted-foreground text-xs">
                Tus tenants
              </DropdownMenuLabel>
              {session.memberships.map((membership) => (
                <DropdownMenuItem
                  key={membership.tenantId}
                  onSelect={async () => {
                    if (membership.tenantId === session.tenant?.id) return
                    if (await switchTo(membership.tenantId))
                      await navigate({ to: '/' })
                  }}
                >
                  <span className="flex-1 truncate">
                    {membership.tenantName}
                  </span>
                  {membership.tenantId === session.tenant?.id && (
                    <Check aria-label="Activo" />
                  )}
                </DropdownMenuItem>
              ))}
            </DropdownMenuContent>
          </DropdownMenu>
        ) : (
          trigger
        )}
      </SidebarMenuItem>
    </SidebarMenu>
  )
}
