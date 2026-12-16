import { useForm } from '@tanstack/react-form'
import { MailCheck } from 'lucide-react'
import { useState } from 'react'
import { useForgotPassword } from '@/api/generated/identity/identity'
import { FormAlert, TextField } from '@/components/form-fields'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { toFormErrors } from '@/lib/form-errors'
import { forgotPasswordSchema } from '../schemas'

// La respuesta es la misma exista o no la cuenta: no revela qué correos están registrados.
export function ForgotPasswordForm() {
  const forgotPassword = useForgotPassword()
  const [sentTo, setSentTo] = useState<string | null>(null)

  const form = useForm({
    defaultValues: { email: '' },
    validators: {
      onChange: forgotPasswordSchema,
      onSubmitAsync: async ({ value }) => {
        try {
          await forgotPassword.mutateAsync({ data: value })
          setSentTo(value.email.trim())
          return null
        } catch (error) {
          return toFormErrors(
            error,
            'No pudimos enviar el correo. Intenta de nuevo.',
          )
        }
      },
    },
  })

  if (sentTo) {
    return (
      <Alert>
        <MailCheck aria-hidden />
        <AlertTitle>Revisa tu correo</AlertTitle>
        <AlertDescription>
          Si {sentTo} tiene una cuenta, te enviamos un enlace para restablecer
          la contraseña. El enlace vence en unas horas.
        </AlertDescription>
      </Alert>
    )
  }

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
      <form.Subscribe selector={(state) => state.isSubmitting}>
        {(isSubmitting) => (
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? 'Enviando…' : 'Enviar enlace'}
          </Button>
        )}
      </form.Subscribe>
    </form>
  )
}
