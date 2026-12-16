import { createFileRoute } from '@tanstack/react-router'
import { PageHeader } from '@/components/page-header'
import { useSession } from '@/modules/identity'

export const Route = createFileRoute('/_app/')({
  component: HomePage,
})

function HomePage() {
  const session = useSession()
  const where = session.impersonation?.tenantName ?? session.tenant?.name

  return (
    <div className="space-y-6">
      <PageHeader
        title={`Hola, ${session.user?.displayName ?? ''}`}
        description={
          where
            ? `Estás trabajando en ${where}. Las funciones de envío llegan fase a fase.`
            : 'Administras la plataforma. Desde Tenants creas organizaciones e invitas a su administrador.'
        }
      />
    </div>
  )
}
