import { useForm } from '@tanstack/react-form'
import { useQueryClient } from '@tanstack/react-query'
import { Copy, KeyRound } from 'lucide-react'
import { useEffect, useState } from 'react'
import { toast } from 'sonner'
import { z } from 'zod'
import {
  createApiKey,
  getListApiKeysQueryKey,
  useListApiKeysSuspense,
  useRevokeApiKey,
} from '@/api/generated/identity/identity'
import { CreateApiKeyBody } from '@/api/generated/identity/identity.zod'
import { FormAlert, TextField, FieldErrors } from '@/components/form-fields'
import { PageHeader } from '@/components/page-header'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from '@/components/ui/dialog'
import { Label } from '@/components/ui/label'
import { fieldErrors, toFormErrors } from '@/lib/form-errors'
import { integrationPermissions, Permissions } from '@/lib/permissions'
import { useSession } from '../hooks/session'
import { RevokeAccess } from './revoke-access'

const schema = CreateApiKeyBody.extend({
  name: z
    .string()
    .trim()
    .min(1, 'Escribe un nombre.')
    .max(100, 'Usa hasta 100 caracteres.'),
  expiresAt: z.string(),
  permissions: z.array(z.string()).min(1, 'Selecciona un permiso.'),
})

export function CreateKeyDialog() {
  const query = useQueryClient()
  // Solo se ofrecen los permisos delegables que tiene quien crea la clave (el backend lo vuelve a validar).
  const session = useSession()
  const delegable = integrationPermissions.filter((p) =>
    session.permissions.includes(p.permission),
  )
  const [open, setOpen] = useState(false)
  const [secret, setSecret] = useState('')
  const form = useForm({
    defaultValues: {
      name: '',
      expiresAt: '',
      permissions: [Permissions.integrationRead] as string[],
    },
    validators: {
      onChange: schema,
      onSubmitAsync: async ({ value }) => {
        try {
          // El secreto se conserva solo en el diálogo, fuera de la caché de mutaciones.
          const key = await createApiKey({
            ...value,
            expiresAt: value.expiresAt
              ? new Date(value.expiresAt).toISOString()
              : null,
          })
          setSecret(key.secret)
          void query.invalidateQueries({ queryKey: getListApiKeysQueryKey() })
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos crear la clave.')
        }
      },
    },
  })
  function toggle(next: boolean) {
    if (!next && form.state.isSubmitting) return
    setOpen(next)
    if (!next) {
      setSecret('')
      form.reset()
    }
  }
  return (
    <Dialog open={open} onOpenChange={toggle}>
      <DialogTrigger asChild>
        <Button>
          <KeyRound aria-hidden />
          Crear clave
        </Button>
      </DialogTrigger>
      <DialogContent onInteractOutside={(event) => event.preventDefault()}>
        <DialogHeader>
          <DialogTitle>
            {secret ? 'Guarda tu clave' : 'Crear clave de API'}
          </DialogTitle>
          <DialogDescription>
            {secret
              ? 'Solo se mostrará una vez. Guárdala en un gestor de secretos.'
              : 'La clave pertenece al tenant y seguirá activa hasta su vencimiento o revocación.'}
          </DialogDescription>
        </DialogHeader>
        {secret ? (
          <>
            <code className="bg-muted rounded-md p-3 text-sm break-all">
              {secret}
            </code>
            <DialogFooter>
              <Button
                variant="outline"
                onClick={() =>
                  void navigator.clipboard.writeText(secret).then(
                    () => toast.success('Clave copiada'),
                    () => toast.error('Copia la clave manualmente.'),
                  )
                }
              >
                <Copy aria-hidden />
                Copiar
              </Button>
              <Button onClick={() => toggle(false)}>Listo</Button>
            </DialogFooter>
          </>
        ) : (
          <form
            className="grid gap-4"
            onSubmit={(e) => {
              e.preventDefault()
              void form.handleSubmit()
            }}
          >
            <form.Subscribe selector={(s) => s.errorMap.onSubmit}>
              {(error) => <FormAlert message={error} />}
            </form.Subscribe>
            <form.Field name="name">
              {(field) => (
                <TextField
                  field={field}
                  label="Nombre"
                  placeholder="Por ejemplo, sistema de pedidos"
                  autoComplete="off"
                />
              )}
            </form.Field>
            <form.Field name="expiresAt">
              {(field) => (
                <TextField
                  field={field}
                  label="Vencimiento (opcional)"
                  type="datetime-local"
                />
              )}
            </form.Field>
            <form.Field name="permissions">
              {(field) => (
                <fieldset className="grid gap-2">
                  <legend className="mb-2 text-sm font-medium">Permisos</legend>
                  {delegable.map(({ permission, label }) => (
                    <Label key={permission}>
                      <input
                        type="checkbox"
                        checked={field.state.value.includes(permission)}
                        onChange={(e) =>
                          field.handleChange(
                            e.target.checked
                              ? [...field.state.value, permission]
                              : field.state.value.filter(
                                  (p) => p !== permission,
                                ),
                          )
                        }
                      />
                      {label}
                    </Label>
                  ))}
                  <FieldErrors errors={fieldErrors(field)} />
                </fieldset>
              )}
            </form.Field>
            <DialogFooter>
              <form.Subscribe
                selector={(s) => [s.canSubmit, s.isSubmitting] as const}
              >
                {([canSubmit, busy]) => (
                  <Button type="submit" disabled={!canSubmit || busy}>
                    {busy ? 'Creando…' : 'Generar clave'}
                  </Button>
                )}
              </form.Subscribe>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  )
}

export function ApiKeysPage() {
  const { data } = useListApiKeysSuspense()
  const query = useQueryClient()
  const session = useSession()
  const [now, setNow] = useState(Date.now)
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 30000)
    return () => window.clearInterval(timer)
  }, [])
  const revoke = useRevokeApiKey({
    mutation: {
      onSuccess: () => {
        toast.success('Clave revocada')
        void query.invalidateQueries({ queryKey: getListApiKeysQueryKey() })
      },
      onError: () => toast.error('No pudimos revocar la clave.'),
    },
  })
  return (
    <section className="grid gap-6">
      <PageHeader
        title="Claves de API"
        description="Acceso de las integraciones de este tenant a la API y a MCP."
        actions={
          !session.impersonation && <CreateKeyDialog key={session.tenant?.id} />
        }
      />
      {data.length === 0 ? (
        <p className="text-muted-foreground rounded-lg border border-dashed p-8 text-center">
          Aún no hay claves de API.
        </p>
      ) : (
        <ul className="divide-y rounded-lg border">
          {data.map((key) => {
            const status = key.revokedAt
              ? 'Revocada'
              : key.expiresAt && Date.parse(key.expiresAt) <= now
                ? 'Vencida'
                : 'Activa'
            return (
              <li
                key={key.id}
                className="flex flex-wrap items-center justify-between gap-4 p-4"
              >
                <div className="grid gap-1">
                  <div className="flex items-center gap-2">
                    <strong>{key.name}</strong>
                    <Badge
                      variant={status === 'Activa' ? 'default' : 'secondary'}
                    >
                      {status}
                    </Badge>
                  </div>
                  <code className="text-muted-foreground text-sm">
                    {key.prefix}…
                  </code>
                  <p className="text-muted-foreground text-sm">
                    {key.expiresAt
                      ? 'Vence el ' +
                        new Date(key.expiresAt).toLocaleString('es-CO')
                      : 'Sin vencimiento'}
                  </p>
                </div>
                {status === 'Activa' && (
                  <RevokeAccess
                    name={key.name}
                    disabled={revoke.isPending}
                    onConfirm={() => revoke.mutate({ id: key.id })}
                  />
                )}
              </li>
            )
          })}
        </ul>
      )}
    </section>
  )
}
