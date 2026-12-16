import {
  Link,
  createFileRoute,
  redirect,
  useRouter,
} from '@tanstack/react-router'
import { z } from 'zod'
import { safeRedirect } from '@/lib/permissions'
import {
  LoginForm,
  sessionQueryOptions,
  useApplySession,
} from '@/modules/identity'

export const Route = createFileRoute('/_auth/login')({
  validateSearch: z.object({
    redirect: z.string().optional().catch(undefined),
  }),
  beforeLoad: async ({ context, search }) => {
    const session = await context.queryClient.ensureQueryData(
      sessionQueryOptions(),
    )
    if (session.setupRequired) throw redirect({ to: '/setup' })
    if (session.isAuthenticated)
      throw redirect({ href: safeRedirect(search.redirect) })
  },
  component: LoginPage,
})

function LoginPage() {
  const { redirect: target } = Route.useSearch()
  const router = useRouter()
  const applySession = useApplySession()

  return (
    <div className="grid gap-6">
      <div className="space-y-1">
        <h1 className="text-2xl font-semibold tracking-tight">
          Iniciar sesión
        </h1>
        <p className="text-muted-foreground text-sm">
          Ingresa con tu correo y contraseña.
        </p>
      </div>
      <LoginForm
        onSignedIn={async (session) => {
          await applySession(session)
          await router.navigate({ href: safeRedirect(target) })
        }}
      />
      <Link
        to="/forgot-password"
        className="text-muted-foreground text-sm underline-offset-4 hover:underline"
      >
        ¿Olvidaste tu contraseña?
      </Link>
    </div>
  )
}
