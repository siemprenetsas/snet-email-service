import { useForm } from '@tanstack/react-form'
import { useQuery } from '@tanstack/react-query'
import { CircleAlert } from 'lucide-react'
import {
  lookupInvitation,
  useAcceptInvitation,
} from '@/api/generated/identity/identity'
import type {
  LookupInvitationResponse,
  SessionResponse,
} from '@/api/generated/model'
import { FormAlert, TextField } from '@/components/form-fields'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Skeleton } from '@/components/ui/skeleton'
import { errorMessage, toFormErrors } from '@/lib/form-errors'
import {
  PASSWORD_MIN_LENGTH,
  acceptInvitationSchema,
  roleLabels,
} from '../schemas'

type Props = {
  token: string
  session: SessionResponse
  onAccepted: (session: SessionResponse) => Promise<void> | void
  onLoginRequired: () => void
}

const statusMessages: Record<string, string> = {
  Accepted: 'Esta invitación ya fue aceptada. Inicia sesión para entrar.',
  Revoked: 'Esta invitación fue revocada. Pide una nueva a quien te invitó.',
  Expired: 'Esta invitación venció. Pide una nueva a quien te invitó.',
}

// Aceptar una invitación: crea la cuenta (persona nueva) o la vincula a la sesión de la cuenta invitada.
export function AcceptInvitation({
  token,
  session,
  onAccepted,
  onLoginRequired,
}: Props) {
  // El token nunca entra en la URL de la petición: viaja en el cuerpo del POST.
  const lookup = useQuery({
    queryKey: ['invitation-lookup', token],
    queryFn: () => lookupInvitation({ token }),
    retry: false,
    staleTime: Infinity,
  })

  if (lookup.isPending) {
    return (
      <div className="grid gap-3" aria-busy="true">
        <Skeleton className="h-6 w-2/3" />
        <Skeleton className="h-10 w-full" />
        <Skeleton className="h-10 w-full" />
      </div>
    )
  }

  if (lookup.isError) {
    return (
      <Problem
        title="No encontramos la invitación"
        message={errorMessage(lookup.error, 'El enlace no es válido.')}
      />
    )
  }

  const invitation = lookup.data
  const summary = (
    <p className="text-muted-foreground text-sm">
      Te invitaron a{' '}
      <strong className="text-foreground">{invitation.tenantName}</strong> como{' '}
      <strong className="text-foreground">
        {roleLabels[invitation.role] ?? invitation.role}
      </strong>{' '}
      con el correo{' '}
      <strong className="text-foreground">{invitation.email}</strong>.
    </p>
  )

  if (invitation.status !== 'Pending') {
    return (
      <div className="grid gap-4">
        {summary}
        <Problem
          title="La invitación no está disponible"
          message={statusMessages[invitation.status] ?? ''}
        />
      </div>
    )
  }

  return (
    <div className="grid gap-4">
      {summary}
      {invitation.accountExists ? (
        <ExistingAccount
          token={token}
          invitation={invitation}
          session={session}
          onAccepted={onAccepted}
          onLoginRequired={onLoginRequired}
        />
      ) : (
        <NewAccountForm token={token} onAccepted={onAccepted} />
      )}
    </div>
  )
}

function ExistingAccount({
  token,
  invitation,
  session,
  onAccepted,
  onLoginRequired,
}: Omit<Props, 'token'> & {
  token: string
  invitation: LookupInvitationResponse
}) {
  const accept = useAcceptInvitation()
  const signedInEmail = session.user?.email.toLowerCase()

  if (!session.isAuthenticated) {
    return (
      <>
        <p className="text-sm">
          Ya tienes una cuenta. Inicia sesión con ella para aceptar.
        </p>
        <Button onClick={onLoginRequired}>Iniciar sesión para aceptar</Button>
      </>
    )
  }

  if (signedInEmail !== invitation.email.toLowerCase()) {
    return (
      <Problem
        title="La invitación es para otra cuenta"
        message={`Iniciaste sesión como ${session.user?.email}. Cierra sesión e ingresa con ${invitation.email}.`}
      />
    )
  }

  return (
    <>
      {accept.isError && (
        <FormAlert
          message={errorMessage(
            accept.error,
            'No pudimos aceptar la invitación.',
          )}
        />
      )}
      <Button
        disabled={accept.isPending}
        onClick={async () => {
          const result = await accept
            .mutateAsync({ data: { token, displayName: null, password: null } })
            .catch(() => null)
          if (result) await onAccepted(result)
        }}
      >
        {accept.isPending ? 'Aceptando…' : 'Aceptar invitación'}
      </Button>
    </>
  )
}

function NewAccountForm({
  token,
  onAccepted,
}: Pick<Props, 'token' | 'onAccepted'>) {
  const accept = useAcceptInvitation()

  const form = useForm({
    defaultValues: { displayName: '', password: '' },
    validators: {
      onChange: acceptInvitationSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await onAccepted(
            await accept.mutateAsync({ data: { token, ...value } }),
          )
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos crear tu cuenta.')
        }
      },
    },
  })

  return (
    <form
      noValidate
      className="grid gap-4"
      onSubmit={(event) => {
        event.preventDefault()
        void form.handleSubmit()
      }}
    >
      <form.Subscribe selector={(state) => state.errorMap.onSubmit}>
        {(error) => <FormAlert message={error} />}
      </form.Subscribe>
      <form.Field name="displayName">
        {(field) => (
          <TextField
            field={field}
            label="Tu nombre"
            autoComplete="name"
            autoFocus
          />
        )}
      </form.Field>
      <form.Field name="password">
        {(field) => (
          <TextField
            field={field}
            label="Contraseña"
            type="password"
            autoComplete="new-password"
            description={`Mínimo ${PASSWORD_MIN_LENGTH} caracteres.`}
          />
        )}
      </form.Field>
      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(isSubmitting) => (
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Creando cuenta…' : 'Crear cuenta y entrar'}
          </Button>
        )}
      </form.Subscribe>
    </form>
  )
}

function Problem({ title, message }: { title: string; message: string }) {
  return (
    <Alert variant="destructive">
      <CircleAlert aria-hidden />
      <AlertTitle>{title}</AlertTitle>
      <AlertDescription>{message}</AlertDescription>
    </Alert>
  )
}
