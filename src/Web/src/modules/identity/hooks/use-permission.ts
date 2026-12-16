import { hasPermission, type Permission } from '@/lib/permissions'
import { useSession } from './session'

export function usePermission(permission: Permission): boolean {
  return hasPermission(useSession(), permission)
}
