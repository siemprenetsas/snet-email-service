import { useSuspenseQuery } from '@tanstack/react-query'
import {
  createFileRoute,
  useNavigate,
  useRouterState,
} from '@tanstack/react-router'
import { Alert, AlertDescription } from '@/components/ui/alert'
import {
  AcceptInvitation,
  readFragment,
  sessionQueryOptions,
  useApplySession,
} from '@/modules/identity'

// El token llega en el fragmento (#token=...). Si hay que iniciar sesión primero, se guarda en sessionStorage
// para no ponerlo en la URL del login.
const PENDING_TOKEN_KEY = 'pending-invitation-token'

export const Route = createFileRoute('/_auth/invitations/accept')({
  loader: ({ context }) =>
    context.queryClient.ensureQueryData(sessionQueryOptions()),
  component: AcceptInvitationPage,
})

function AcceptInvitationPage() {
  const hash = useRouterState({ select: (state) => state.location.hash })
  const { data: session } = useSuspenseQuery(sessionQueryOptions())
  const navigate = useNavigate()
  const applySession = useApplySession()
  const token =
    readFragment(hash).get('token') ?? sessionStorage.getItem(PENDING_TOKEN_KEY)

  return (
    <div className="grid gap-6">
      <h1 className="text-2xl font-semibold tracking-tight">Invitación</h1>
      {token ? (
        <AcceptInvitation
          token={token}
          session={session}
          onLoginRequired={() => {
            sessionStorage.setItem(PENDING_TOKEN_KEY, token)
            void navigate({
              to: '/login',
              search: { redirect: '/invitations/accept' },
            })
          }}
          onAccepted={async (accepted) => {
            sessionStorage.removeItem(PENDING_TOKEN_KEY)
            await applySession(accepted)
            await navigate({ to: '/' })
          }}
        />
      ) : (
        <Alert variant="destructive">
          <AlertDescription>
            El enlace de la invitación no es válido.
          </AlertDescription>
        </Alert>
      )}
    </div>
  )
}
