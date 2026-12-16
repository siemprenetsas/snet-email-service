import { z } from 'zod'

// Debe coincidir con Tenant.NameMaxLength del backend.
export const TENANT_NAME_MAX_LENGTH = 200

export const createTenantSchema = z.object({
  name: z
    .string()
    .trim()
    .min(1, 'El nombre es obligatorio.')
    .max(
      TENANT_NAME_MAX_LENGTH,
      `El nombre admite máximo ${TENANT_NAME_MAX_LENGTH} caracteres.`,
    ),
  planId: z.string().min(1, 'Elige un plan.'),
  adminEmail: z
    .string()
    .trim()
    .min(1, 'El correo del administrador es obligatorio.')
    .pipe(z.email('El correo no es válido.')),
})

// Paginación por cursor en la URL.
export const tenantsSearchSchema = z.object({
  cursor: z.uuid().optional().catch(undefined),
})

export type TenantsSearch = z.infer<typeof tenantsSearchSchema>
