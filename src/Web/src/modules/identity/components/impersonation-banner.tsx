import { useNavigate } from '@tanstack/react-router'
import { ShieldAlert } from 'lucide-react'
import { toast } from 'sonner'
import { useEndImpersonation } from '@/api/generated/identity/identity'
import { Button } from '@/components/ui/button'
import { errorMessage } from '@/lib/form-errors'
import { formatDateTime } from '@/lib/format'
import { useApplySession, useSession } from '../hooks/session'

// Aviso permanente mientras un SuperAdmin suplanta a un tenant. Todo lo que haga queda auditado con su id.
export function ImpersonationBanner() {
  const session = useSession()
  const navigate = useNavigate()
  const applySession = useApplySession()
  const end = useEndImpersonation()

  if (!session.impersonation) return null

  return (
    <div
      role="status"
      className="bg-destructive/10 text-destructive border-destructive/30 flex flex-wrap items-center gap-3 border-b px-4 py-2 text-sm"
    >
      <ShieldAlert className="size-4 shrink-0" aria-hidden />
      <p className="flex-1">
        Estás suplantando a <strong>{session.impersonation.tenantName}</strong>{' '}
        hasta el {formatDateTime(session.impersonation.expiresAt)}. Todo lo que
        hagas queda auditado.
      </p>
      <Button
        size="sm"
        variant="outline"
        disabled={end.isPending}
        onClick={async () => {
          try {
            await applySession(await end.mutateAsync())
            await navigate({ to: '/' })
          } catch (error) {
            toast.error(
              errorMessage(error, 'No pudimos terminar la suplantación.'),
            )
          }
        }}
      >
        Terminar suplantación
      </Button>
    </div>
  )
}
