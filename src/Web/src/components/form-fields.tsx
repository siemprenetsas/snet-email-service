import type { AnyFieldApi } from '@tanstack/react-form'
import { CircleAlert } from 'lucide-react'
import type { ComponentProps } from 'react'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { fieldErrors } from '@/lib/form-errors'

type TextFieldProps = {
  field: AnyFieldApi
  label: string
  description?: string
} & Pick<
  ComponentProps<'input'>,
  'type' | 'autoComplete' | 'placeholder' | 'autoFocus'
>

// Campo de texto de TanStack Form con label, ayuda y error accesible (skill `forms`).
export function TextField({
  field,
  label,
  description,
  ...input
}: TextFieldProps) {
  const errors = fieldErrors(field)
  const descriptionId = description ? `${field.name}-description` : undefined

  return (
    <div className="grid gap-2">
      <Label htmlFor={field.name}>{label}</Label>
      <Input
        id={field.name}
        name={field.name}
        value={field.state.value as string}
        aria-invalid={errors.length > 0}
        aria-describedby={descriptionId}
        onBlur={field.handleBlur}
        onChange={(event) => field.handleChange(event.target.value)}
        {...input}
      />
      {description && (
        <p id={descriptionId} className="text-muted-foreground text-sm">
          {description}
        </p>
      )}
      <FieldErrors errors={errors} />
    </div>
  )
}

export function FieldErrors({ errors }: { errors: string[] }) {
  if (errors.length === 0) return null
  return (
    <p role="alert" className="text-destructive text-sm">
      {errors.join(', ')}
    </p>
  )
}

// Error general del envío (credenciales, conflicto, límite de intentos).
export function FormAlert({ message }: { message: unknown }) {
  if (typeof message !== 'string' || message.length === 0) return null
  return (
    <Alert variant="destructive">
      <CircleAlert aria-hidden />
      <AlertDescription>{message}</AlertDescription>
    </Alert>
  )
}
