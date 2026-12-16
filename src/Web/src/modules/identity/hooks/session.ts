import { useQueryClient, useSuspenseQuery } from '@tanstack/react-query'
import { useRouter } from '@tanstack/react-router'
import { useCallback } from 'react'
import {
  getGetSessionQueryKey,
  getGetSessionSuspenseQueryOptions,
} from '@/api/generated/identity/identity'
import type { SessionResponse } from '@/api/generated/model'

// La sesión (usuario, tenant activo, permisos) es una consulta más: el layout `_app` la precarga en beforeLoad
// y los componentes la leen con useSession. El backend la revalida en cada petición.
export function sessionQueryOptions() {
  return getGetSessionSuspenseQueryOptions({ query: { staleTime: 60_000 } })
}

export function useSession(): SessionResponse {
  return useSuspenseQuery(sessionQueryOptions()).data
}

// Tras login, setup, cambio de tenant o suplantación: guarda la sesión nueva, descarta los datos del
// tenant anterior y vuelve a evaluar las guardas de las rutas.
export function useApplySession() {
  const queryClient = useQueryClient()
  const router = useRouter()

  return useCallback(
    async (session: SessionResponse) => {
      const sessionKey = getGetSessionQueryKey()
      queryClient.setQueryData(sessionKey, session)
      queryClient.removeQueries({
        predicate: (query) => query.queryKey[0] !== sessionKey[0],
      })
      await router.invalidate()
    },
    [queryClient, router],
  )
}
