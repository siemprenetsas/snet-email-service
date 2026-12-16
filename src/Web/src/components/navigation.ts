import type { LucideIcon } from 'lucide-react'
import { Building2, House, Users } from 'lucide-react'
import { Permissions, type Permission } from '@/lib/permissions'

// Navegación declarativa de la app. Cada entrada declara su permiso: el sidebar oculta las que no corresponden.
export type NavItem = {
  to: '/' | '/settings/members' | '/platform/tenants'
  label: string
  icon: LucideIcon
  permission?: Permission
}

export const navItems: NavItem[] = [
  { to: '/', label: 'Inicio', icon: House },
  {
    to: '/settings/members',
    label: 'Miembros',
    icon: Users,
    permission: Permissions.membersRead,
  },
  {
    to: '/platform/tenants',
    label: 'Tenants',
    icon: Building2,
    permission: Permissions.tenantsRead,
  },
]
