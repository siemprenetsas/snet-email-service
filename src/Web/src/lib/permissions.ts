import { redirect } from '@tanstack/react-router'
import type { SessionResponse } from '@/api/generated/model'

// Permisos que la UI consulta. Son los mismos códigos de <Module>Permissions del backend (skill `authorization`).
export const Permissions = {
  apiKeysManage: 'identity.apikeys.manage',
  connectionsManage: 'identity.connections.manage',
  integrationRead: 'identity.integration.read',
  membersRead: 'identity.members.read',
  membersInvite: 'identity.members.invite',
  membersManage: 'identity.members.manage',
  templatesRead: 'templates.read',
  templatesWrite: 'templates.write',
  tenantsRead: 'platform.tenants.read',
  tenantsCreate: 'platform.tenants.create',
} as const

export type Permission = (typeof Permissions)[keyof typeof Permissions]

// Permisos que se pueden delegar a integraciones (API keys y agentes OAuth), con su scope. Coincide con
// IntegrationPermissions del backend, que vuelve a validar cada concesión.
export const integrationPermissions: {
  permission: Permission
  label: string
  scope: 'mcp:read' | 'mcp:write'
}[] = [
  {
    permission: Permissions.integrationRead,
    label: 'Consultar identidad y permisos',
    scope: 'mcp:read',
  },
  {
    permission: Permissions.templatesRead,
    label: 'Consultar y previsualizar plantillas',
    scope: 'mcp:read',
  },
  {
    permission: Permissions.templatesWrite,
    label: 'Crear, editar y publicar plantillas',
    scope: 'mcp:write',
  },
]

export function permissionLabel(permission: string): string {
  return (
    integrationPermissions.find((p) => p.permission === permission)?.label ??
    permission
  )
}

export function hasPermission(
  session: Pick<SessionResponse, 'permissions'>,
  permission: Permission,
): boolean {
  return session.permissions.includes(permission)
}

// Guarda de beforeLoad: sin el permiso, la ruta lleva a /forbidden. El backend valida siempre de nuevo.
export function requirePermission(
  context: { auth: Pick<SessionResponse, 'permissions'> },
  permission: Permission,
): void {
  if (!hasPermission(context.auth, permission)) {
    throw redirect({ to: '/forbidden' })
  }
}

// Solo rutas locales: empiezan con "/" y no con "//". Se rechazan también "\" y los caracteres de control: el
// parser de URLs del navegador descarta tabs y saltos de línea, y "/\t/sitio" terminaría en "//sitio"
// (redirección abierta).
export function safeRedirect(value: unknown, fallback = '/'): string {
  if (typeof value !== 'string' || !value.startsWith('/')) return fallback
  if (value.startsWith('//') || [...value].some(isUnsafeChar)) return fallback
  return value
}

function isUnsafeChar(char: string): boolean {
  const code = char.charCodeAt(0)
  return char === '\\' || code < 0x20 || code === 0x7f
}
