import { createFileRoute, redirect, useNavigate } from '@tanstack/react-router'
import {
  SetupForm,
  sessionQueryOptions,
  useApplySession,
} from '@/modules/identity'

// Configuración inicial: solo existe mientras la plataforma no tiene SuperAdmin.
export const Route = createFileRoute('/_auth/setup')({
  beforeLoad: async ({ context }) => {
    const session = await context.queryClient.ensureQueryData(
      sessionQueryOptions(),
    )
    if (!session.setupRequired) throw redirect({ to: '/login' })
  },
  component: SetupPage,
})

function SetupPage() {
  const navigate = useNavigate()
  const applySession = useApplySession()

  return (
    <div className="grid gap-6">
      <div className="space-y-1">
        <h1 className="text-2xl font-semibold tracking-tight">
          Configura la plataforma
        </h1>
        <p className="text-muted-foreground text-sm">
          Crea la cuenta del administrador de plataforma. Solo se hace una vez.
        </p>
      </div>
      <SetupForm
        onCompleted={async (session) => {
          await applySession(session)
          await navigate({ to: '/' })
        }}
      />
    </div>
  )
}
