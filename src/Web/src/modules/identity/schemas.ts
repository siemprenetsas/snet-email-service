import { z } from 'zod'

// Reglas de forma de los formularios de identidad. Las de negocio (credenciales, códigos, tokens) las valida
// el backend. Deben coincidir con IdentityValidation del backend.
export const PASSWORD_MIN_LENGTH = 12
export const PASSWORD_MAX_LENGTH = 128

const email = z
  .string()
  .trim()
  .min(1, 'El correo es obligatorio.')
  .pipe(z.email('El correo no es válido.'))

const newPassword = z
  .string()
  .min(
    PASSWORD_MIN_LENGTH,
    `La contraseña debe tener al menos ${PASSWORD_MIN_LENGTH} caracteres.`,
  )
  .max(
    PASSWORD_MAX_LENGTH,
    `La contraseña admite máximo ${PASSWORD_MAX_LENGTH} caracteres.`,
  )

const displayName = z
  .string()
  .trim()
  .min(1, 'El nombre es obligatorio.')
  .max(200, 'El nombre admite máximo 200 caracteres.')

export const loginSchema = z.object({
  email,
  password: z.string().min(1, 'La contraseña es obligatoria.'),
})

export const setupSchema = z.object({
  code: z.string().trim().min(1, 'El código de configuración es obligatorio.'),
  email,
  displayName,
  password: newPassword,
})

export const forgotPasswordSchema = z.object({ email })

export const resetPasswordSchema = z
  .object({ newPassword, confirmPassword: z.string() })
  .refine((value) => value.newPassword === value.confirmPassword, {
    message: 'Las contraseñas no coinciden.',
    path: ['confirmPassword'],
  })

export const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'La contraseña actual es obligatoria.'),
    newPassword,
    confirmPassword: z.string(),
  })
  .refine((value) => value.newPassword === value.confirmPassword, {
    message: 'Las contraseñas no coinciden.',
    path: ['confirmPassword'],
  })

export const acceptInvitationSchema = z.object({
  displayName,
  password: newPassword,
})

export const TENANT_ROLES = ['Admin', 'Editor', 'Viewer'] as const
export type TenantRole = (typeof TENANT_ROLES)[number]

export const roleLabels: Record<string, string> = {
  Admin: 'Administrador',
  Editor: 'Editor',
  Viewer: 'Lector',
}

export const inviteMemberSchema = z.object({
  email,
  role: z.enum(TENANT_ROLES, 'Elige un rol.'),
})

// Los tokens de los enlaces de correo viajan en el fragmento (#), que el navegador no envía al servidor.
export function readFragment(hash: string): URLSearchParams {
  return new URLSearchParams(hash.startsWith('#') ? hash.slice(1) : hash)
}
