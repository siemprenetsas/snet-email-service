import type { AnyFieldApi } from '@tanstack/react-form'
import { ApiError, toFieldErrors } from '@/api/http'

// Resultado de onSubmitAsync de TanStack Form cuando la API rechaza el envío (skill `forms`):
// los 400 con errores de campo van a cada campo; el resto (401, 409, 429...) se muestra arriba del formulario.
export function toFormErrors(
  error: unknown,
  fallback: string,
): { form?: string; fields: Record<string, string> } {
  if (error instanceof ApiError) {
    if (error.status === 400 && Object.keys(error.errors).length > 0) {
      return toFieldErrors(error)
    }
    if (error.status === 429) {
      return {
        form: 'Hiciste demasiados intentos. Espera un minuto y vuelve a intentarlo.',
        fields: {},
      }
    }
    return { form: error.detail ?? error.title, fields: {} }
  }
  return { form: fallback, fields: {} }
}

// Mensaje de un error de mutación para un toast.
export function errorMessage(error: unknown, fallback: string): string {
  if (error instanceof ApiError) return error.detail ?? error.title
  return fallback
}

// Solo se muestran los errores de campos que la persona ya tocó (o de todos al enviar).
export function fieldErrors(field: AnyFieldApi): string[] {
  if (field.state.meta.isValid || !field.state.meta.isTouched) return []
  return field.state.meta.errors
    .map((error: unknown) =>
      typeof error === 'string'
        ? error
        : (error as { message?: string } | undefined)?.message,
    )
    .filter((message): message is string => Boolean(message))
}
