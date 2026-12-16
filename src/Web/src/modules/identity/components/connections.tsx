import { useQueryClient } from '@tanstack/react-query'
import { toast } from 'sonner'
import {
  getListAuthorizedConnectionsQueryKey,
  useDecideAuthorizationConsent,
  useGetAuthorizationConsentSuspense,
  useListAuthorizedConnectionsSuspense,
  useRevokeAuthorizedConnection,
} from '@/api/generated/identity/identity'
import { PageHeader } from '@/components/page-header'
import { Button } from '@/components/ui/button'
import {
  Card,
  CardContent,
  CardHeader,
  CardTitle,
  CardDescription,
  CardFooter,
} from '@/components/ui/card'
import { permissionLabel } from '@/lib/permissions'
import { useSession } from '../hooks/session'
import { RevokeAccess } from './revoke-access'

const labels: Record<string, string> = {
  'mcp:read': 'Consultar datos que puedes leer',
  'mcp:write': 'Crear y editar datos según tus permisos',
  'mcp:send': 'Ejecutar envíos autorizados',
  offline_access: 'Renovar el acceso sin conexión hasta por 30 días',
}

function AccessList({
  scopes,
  permissions,
}: {
  scopes: string[]
  permissions: string[]
}) {
  return (
    <div className="grid gap-2 text-sm">
      <ul className="text-muted-foreground list-inside list-disc">
        {scopes.map((s) => (
          <li key={s}>{labels[s] ?? s}</li>
        ))}
      </ul>
      {permissions.length > 0 && (
        <p className="text-muted-foreground">
          Con tus permisos podrá:{' '}
          {permissions.map(permissionLabel).join(', ').toLowerCase()}.
        </p>
      )}
    </div>
  )
}

export function ConsentPage({ ticket }: { ticket: string }) {
  const { data } = useGetAuthorizationConsentSuspense(ticket)
  const { tenant, user, impersonation } = useSession()
  const decide = useDecideAuthorizationConsent()
  if (!tenant || !user || impersonation)
    return <p role="alert">Se requiere una sesión propia en el tenant.</p>
  function submit(approved: boolean) {
    if (!tenant || !user) return
    decide.mutate(
      {
        data: {
          ticket,
          approved,
          expectedUser: user.id,
          expectedTenant: tenant.id,
        },
      },
      {
        onSuccess: ({ url }) => {
          if (url.startsWith('/connect/authorize?continuation='))
            window.location.assign(url)
        },
      },
    )
  }
  return (
    <Card className="mx-auto max-w-lg">
      <CardHeader>
        <CardTitle>¿Permitir el acceso de {data.clientName}?</CardTitle>
        <CardDescription>
          Confirma que reconoces el dominio{' '}
          <strong className="text-foreground break-all">
            {new URL(data.clientId).hostname}
          </strong>{' '}
          antes de continuar.
        </CardDescription>
      </CardHeader>
      <CardContent className="grid gap-4">
        <p>
          El agente solicita acceso a <strong>{tenant.name}</strong> con tu
          cuenta <strong>{user.email}</strong>.
        </p>
        <AccessList scopes={data.scopes} permissions={data.permissions} />
        {data.permissions.length === 0 && (
          <p role="alert" className="text-destructive text-sm">
            Tu rol no permite ninguna de las acciones que solicita el agente. Si
            continúas, la conexión será rechazada.
          </p>
        )}
        <p className="text-muted-foreground text-sm">
          Puedes revocar el acceso en Mis conexiones.
        </p>
        {decide.isError && (
          <p role="alert">
            No pudimos continuar. Reinicia la autorización desde el agente.
          </p>
        )}
      </CardContent>
      <CardFooter className="justify-end gap-2">
        <Button
          variant="outline"
          disabled={decide.isPending}
          onClick={() => submit(false)}
        >
          Rechazar
        </Button>
        <Button disabled={decide.isPending} onClick={() => submit(true)}>
          Autorizar acceso
        </Button>
      </CardFooter>
    </Card>
  )
}

export function ConnectionsPage() {
  const { data } = useListAuthorizedConnectionsSuspense()
  const query = useQueryClient()
  const revoke = useRevokeAuthorizedConnection({
    mutation: {
      onSuccess: () => {
        toast.success('Acceso revocado')
        void query.invalidateQueries({
          queryKey: getListAuthorizedConnectionsQueryKey(),
        })
      },
      onError: () => toast.error('No pudimos revocar la conexión.'),
    },
  })
  return (
    <section className="grid gap-6">
      <PageHeader
        title="Mis conexiones"
        description="Agentes que autorizaste a trabajar con tu cuenta en este tenant."
      />
      {data.length === 0 ? (
        <p className="text-muted-foreground rounded-lg border border-dashed p-8 text-center">
          No hay agentes autorizados.
        </p>
      ) : (
        <ul className="divide-y rounded-lg border">
          {data.map((c) => (
            <li
              key={c.id}
              className="flex flex-wrap items-center justify-between gap-4 p-4"
            >
              <div className="grid gap-1">
                <strong>{c.clientName}</strong>
                <p className="text-muted-foreground text-sm break-all">
                  {new URL(c.clientId).hostname}
                </p>
                <AccessList scopes={c.scopes} permissions={c.permissions} />
                <p className="text-muted-foreground text-sm">
                  Vence el {new Date(c.expiresAt).toLocaleString('es-CO')}
                </p>
              </div>
              <RevokeAccess
                name={c.clientName}
                disabled={revoke.isPending}
                onConfirm={() => revoke.mutate({ id: c.id })}
              />
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
