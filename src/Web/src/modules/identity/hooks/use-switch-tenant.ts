import { toast } from 'sonner'
import { useSwitchTenant as useSwitchTenantMutation } from '@/api/generated/identity/identity'
import { errorMessage } from '@/lib/form-errors'
import { useApplySession } from './session'

// Cambia el tenant activo: la cookie se reemite con los permisos del nuevo rol.
export function useSwitchTenant() {
  const applySession = useApplySession()
  const mutation = useSwitchTenantMutation()

  return {
    isPending: mutation.isPending,
    switchTo: async (tenantId: string) => {
      try {
        const session = await mutation.mutateAsync({ data: { tenantId } })
        await applySession(session)
        return session
      } catch (error) {
        toast.error(errorMessage(error, 'No pudimos cambiar de tenant.'))
        return null
      }
    },
  }
}
