import { useForm } from '@tanstack/react-form'
import { useLogin } from '@/api/generated/identity/identity'
import type { SessionResponse } from '@/api/generated/model'
import { FormAlert, TextField } from '@/components/form-fields'
import { Button } from '@/components/ui/button'
import { toFormErrors } from '@/lib/form-errors'
import { loginSchema } from '../schemas'

export function LoginForm({
  onSignedIn,
}: {
  onSignedIn: (session: SessionResponse) => Promise<void> | void
}) {
  const login = useLogin()

  const form = useForm({
    defaultValues: { email: '', password: '' },
    validators: {
      onChange: loginSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await onSignedIn(await login.mutateAsync({ data: value }))
          return null
        } catch (error) {
          return toFormErrors(
            error,
            'No pudimos iniciar sesión. Intenta de nuevo.',
          )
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
      <form.Field name="email">
        {(field) => (
          <TextField
            field={field}
            label="Correo"
            type="email"
            autoComplete="username"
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
            autoComplete="current-password"
          />
        )}
      </form.Field>
      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(isSubmitting) => (
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Ingresando…' : 'Iniciar sesión'}
          </Button>
        )}
      </form.Subscribe>
    </form>
  )
}
