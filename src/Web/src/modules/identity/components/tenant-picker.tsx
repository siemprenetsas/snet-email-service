import { Building2 } from 'lucide-react'
import type { SessionMembership } from '@/api/generated/model'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { roleLabels } from '../schemas'

// Lista de membresías para elegir el tenant con el que se trabaja.
export function TenantPicker({
  memberships,
  disabled,
  onPick,
}: {
  memberships: SessionMembership[]
  disabled?: boolean
  onPick: (tenantId: string) => void
}) {
  if (memberships.length === 0) {
    return (
      <p className="text-muted-foreground">
        Todavía no perteneces a ningún tenant. Pide a un administrador que te
        invite.
      </p>
    )
  }

  return (
    <ul className="grid gap-3">
      {memberships.map((membership) => (
        <li key={membership.tenantId}>
          <Card>
            <CardContent className="flex items-center gap-4">
              <Building2 className="text-muted-foreground size-5" aria-hidden />
              <div className="flex-1">
                <p className="font-medium">{membership.tenantName}</p>
                <p className="text-muted-foreground text-sm">
                  {roleLabels[membership.role] ?? membership.role}
                </p>
              </div>
              <Button
                disabled={disabled}
                aria-label={`Entrar a ${membership.tenantName}`}
                onClick={() => onPick(membership.tenantId)}
              >
                Entrar
              </Button>
            </CardContent>
          </Card>
        </li>
      ))}
    </ul>
  )
}
