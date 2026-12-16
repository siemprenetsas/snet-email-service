import { useForm } from '@tanstack/react-form'
import { useResetPassword } from '@/api/generated/identity/identity'
import { FormAlert, TextField } from '@/components/form-fields'
import { Button } from '@/components/ui/button'
import { toFormErrors } from '@/lib/form-errors'
import { PASSWORD_MIN_LENGTH, resetPasswordSchema } from '../schemas'

export function ResetPasswordForm({
  userId,
  token,
  onReset,
}: {
  userId: string
  token: string
  onReset: () => void
}) {
  const resetPassword = useResetPassword()

  const form = useForm({
    defaultValues: { newPassword: '', confirmPassword: '' },
    validators: {
      onChange: resetPasswordSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await resetPassword.mutateAsync({
            data: { userId, token, newPassword: value.newPassword },
          })
          onReset()
          return null
        } catch (error) {
          return toFormErrors(error, 'No pudimos cambiar la contraseña.')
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
      <form.Field name="newPassword">
        {(field) => (
          <TextField
            field={field}
            label="Nueva contraseña"
            type="password"
            autoComplete="new-password"
            description={`Mínimo ${PASSWORD_MIN_LENGTH} caracteres.`}
            autoFocus
          />
        )}
      </form.Field>
      <form.Field name="confirmPassword">
        {(field) => (
          <TextField
            field={field}
            label="Confirma la contraseña"
            type="password"
            autoComplete="new-password"
          />
        )}
      </form.Field>
      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(isSubmitting) => (
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Guardando…' : 'Cambiar contraseña'}
          </Button>
        )}
      </form.Subscribe>
    </form>
  )
}
