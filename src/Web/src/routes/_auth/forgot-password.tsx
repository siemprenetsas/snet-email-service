import { Link, createFileRoute } from '@tanstack/react-router'
import { ForgotPasswordForm } from '@/modules/identity'

export const Route = createFileRoute('/_auth/forgot-password')({
  component: ForgotPasswordPage,
})

function ForgotPasswordPage() {
  return (
    <div className="grid gap-6">
      <div className="space-y-1">
        <h1 className="text-2xl font-semibold tracking-tight">
          Recupera tu contraseña
        </h1>
        <p className="text-muted-foreground text-sm">
          Te enviaremos un enlace para crear una nueva.
        </p>
      </div>
      <ForgotPasswordForm />
      <Link
        to="/login"
        className="text-muted-foreground text-sm underline-offset-4 hover:underline"
      >
        Volver a iniciar sesión
      </Link>
    </div>
  )
}
