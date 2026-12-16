import { createFileRoute, useNavigate } from '@tanstack/react-router'
import { PageHeader } from '@/components/page-header'
import { ChangePasswordForm } from '@/modules/identity'

export const Route = createFileRoute('/_app/account/password')({
  component: ChangePasswordPage,
})

function ChangePasswordPage() {
  const navigate = useNavigate()

  return (
    <div className="space-y-6">
      <PageHeader
        title="Cambiar contraseña"
        description="Tu sesión actual sigue abierta; las demás se cierran."
      />
      <ChangePasswordForm onChanged={() => void navigate({ to: '/' })} />
    </div>
  )
}
