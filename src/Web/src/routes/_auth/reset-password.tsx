import {
  Link,
  createFileRoute,
  useNavigate,
  useRouterState,
} from '@tanstack/react-router'
import { toast } from 'sonner'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { ResetPasswordForm, readFragment } from '@/modules/identity'

// El enlace del correo trae el usuario y el token en el fragmento (#user=...&token=...).
export const Route = createFileRoute('/_auth/reset-password')({
  component: ResetPasswordPage,
})

function ResetPasswordPage() {
  const hash = useRouterState({ select: (state) => state.location.hash })
  const navigate = useNavigate()
  const fragment = readFragment(hash)
  const userId = fragment.get('user')
  const token = fragment.get('token')

  return (
    <div className="grid gap-6">
      <div className="space-y-1">
        <h1 className="text-2xl font-semibold tracking-tight">
          Nueva contraseña
        </h1>
        <p className="text-muted-foreground text-sm">
          Elige una contraseña que no uses en otros sitios.
        </p>
      </div>
      {userId && token ? (
        <ResetPasswordForm
          userId={userId}
          token={token}
          onReset={() => {
            toast.success('Contraseña actualizada. Ya puedes iniciar sesión.')
            void navigate({ to: '/login' })
          }}
        />
      ) : (
        <Alert variant="destructive">
          <AlertDescription>
            El enlace no es válido.{' '}
            <Link to="/forgot-password">Pide uno nuevo</Link>.
          </AlertDescription>
        </Alert>
      )}
    </div>
  )
}
