import { createFileRoute } from '@tanstack/react-router'
import { z } from 'zod'
import { getGetAuthorizationConsentSuspenseQueryOptions } from '@/api/generated/identity/identity'
import { Permissions, requirePermission } from '@/lib/permissions'
import { ConsentPage } from '@/modules/identity'

export const Route = createFileRoute('/_app/oauth/consent')({
  validateSearch: z.object({ request: z.string().length(32) }),
  beforeLoad: ({ context }) =>
    requirePermission(context, Permissions.connectionsManage),
  loaderDeps: ({ search }) => ({ ticket: search.request }),
  loader: ({ context, deps }) =>
    context.queryClient.ensureQueryData(
      getGetAuthorizationConsentSuspenseQueryOptions(deps.ticket, {
        query: { retry: false },
      }),
    ),
  errorComponent: () => (
    <p role="alert">
      La solicitud de autorización no es válida o ha vencido. Vuelve a iniciar
      la conexión desde el agente.
    </p>
  ),
  component: ConsentRoute,
})

function ConsentRoute() {
  const { request } = Route.useSearch()
  return <ConsentPage ticket={request} />
}
