import { useForm } from '@tanstack/react-form'
import { toast } from 'sonner'
import { useChangePassword } from '@/api/generated/identity/identity'
import { FormAlert, TextField } from '@/components/form-fields'
import { Button } from '@/components/ui/button'
import { toFormErrors } from '@/lib/form-errors'
import { PASSWORD_MIN_LENGTH, changePasswordSchema } from '../schemas'

export function ChangePasswordForm({ onChanged }: { onChanged: () => void }) {
  const changePassword = useChangePassword()

  const form = useForm({
    defaultValues: {
      currentPassword: '',
      newPassword: '',
      confirmPassword: '',
    },
    validators: {
      onChange: changePasswordSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await changePassword.mutateAsync({
            data: {
              currentPassword: value.currentPassword,
              newPassword: value.newPassword,
            },
          })
          toast.success('Contraseña actualizada')
          onChanged()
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
      className="grid max-w-md gap-4"
      onSubmit={(event) => {
        event.preventDefault()
        void form.handleSubmit()
      }}
    >
      <form.Subscribe selector={(state) => state.errorMap.onSubmit}>
        {(error) => <FormAlert message={error} />}
      </form.Subscribe>
      <form.Field name="currentPassword">
        {(field) => (
          <TextField
            field={field}
            label="Contraseña actual"
            type="password"
            autoComplete="current-password"
          />
        )}
      </form.Field>
      <form.Field name="newPassword">
        {(field) => (
          <TextField
            field={field}
            label="Nueva contraseña"
            type="password"
            autoComplete="new-password"
            description={`Mínimo ${PASSWORD_MIN_LENGTH} caracteres.`}
          />
        )}
      </form.Field>
      <form.Field name="confirmPassword">
        {(field) => (
          <TextField
            field={field}
            label="Confirma la nueva contraseña"
            type="password"
            autoComplete="new-password"
          />
        )}
      </form.Field>
      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(isSubmitting) => (
          <div>
            <Button type="submit" disabled={isSubmitting}>
              {isSubmitting ? 'Guardando…' : 'Cambiar contraseña'}
            </Button>
          </div>
        )}
      </form.Subscribe>
    </form>
  )
}
