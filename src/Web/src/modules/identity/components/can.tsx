import type { ReactNode } from 'react'
import type { Permission } from '@/lib/permissions'
import { usePermission } from '../hooks/use-permission'

// Muestra su contenido solo con el permiso. Es una ayuda de UI: el backend valida siempre.
export function Can({
  permission,
  children,
  fallback = null,
}: {
  permission: Permission
  children: ReactNode
  fallback?: ReactNode
}) {
  return usePermission(permission) ? children : fallback
}
