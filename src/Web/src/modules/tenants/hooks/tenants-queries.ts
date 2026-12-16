import { useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import {
  getListPlansSuspenseQueryOptions,
  getListTenantsQueryKey,
  getListTenantsSuspenseQueryOptions,
  useCreateTenant as useCreateTenantMutation,
} from '@/api/generated/tenants/tenants'
import type { TenantsSearch } from '../schemas'

export const TENANTS_PAGE_SIZE = 20

export const tenantsQueryOptions = ({ cursor }: TenantsSearch) =>
  getListTenantsSuspenseQueryOptions({ cursor, pageSize: TENANTS_PAGE_SIZE })

export const plansQueryOptions = () =>
  getListPlansSuspenseQueryOptions({ query: { staleTime: 5 * 60_000 } })

export function useCreateTenant() {
  const queryClient = useQueryClient()
  return useCreateTenantMutation({
    mutation: {
      onSuccess: async () => {
        await queryClient.invalidateQueries({
          queryKey: getListTenantsQueryKey(),
        })
        toast.success(
          'Tenant creado. Enviamos la invitación a su administrador.',
        )
      },
    },
  })
}
