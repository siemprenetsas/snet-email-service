import { useForm } from '@tanstack/react-form'
import { useCompleteSetup } from '@/api/generated/identity/identity'
import type { SessionResponse } from '@/api/generated/model'
import { FormAlert, TextField } from '@/components/form-fields'
import { Button } from '@/components/ui/button'
import { toFormErrors } from '@/lib/form-errors'
import { PASSWORD_MIN_LENGTH, setupSchema } from '../schemas'

// Crea el primer SuperAdmin con el código de un solo uso que el MigrationService escribe en su log.
export function SetupForm({
  onCompleted,
}: {
  onCompleted: (session: SessionResponse) => Promise<void> | void
}) {
  const completeSetup = useCompleteSetup()

  const form = useForm({
    defaultValues: { code: '', email: '', displayName: '', password: '' },
    validators: {
      onChange: setupSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await onCompleted(await completeSetup.mutateAsync({ data: value }))
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos completar la configuración.')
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
      <form.Field name="code">
        {(field) => (
          <TextField
            field={field}
            label="Código de configuración"
            autoComplete="off"
            placeholder="ABCDE-FGHJK-MNPQR-STUVW"
            description="Está en el log del servicio de migraciones (dashboard de Aspire o docker compose logs migrations)."
            autoFocus
          />
        )}
      </form.Field>
      <form.Field name="displayName">
        {(field) => (
          <TextField field={field} label="Nombre" autoComplete="name" />
        )}
      </form.Field>
      <form.Field name="email">
        {(field) => (
          <TextField
            field={field}
            label="Correo"
            type="email"
            autoComplete="username"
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
            {isSubmitting
              ? 'Configurando…'
              : 'Crear administrador de plataforma'}
          </Button>
        )}
      </form.Subscribe>
    </form>
  )
}
