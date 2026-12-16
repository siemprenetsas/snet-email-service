import type { SessionResponse } from '@/api/generated/model'

// Sesión de prueba: un Admin de "Acme" con los permisos de miembros. Cada test cambia lo que necesita.
export function makeSession(
  overrides: Partial<SessionResponse> = {},
): SessionResponse {
  return {
    isAuthenticated: true,
    setupRequired: false,
    user: {
      id: '01a27706-8e3f-79dc-a122-aa30cf2bd401',
      email: 'ana@acme.test',
      displayName: 'Ana',
      isPlatformAdmin: false,
    },
    tenant: {
      id: '01a27706-8e3f-79dc-a122-aa30cf2bd402',
      name: 'Acme',
      role: 'Admin',
    },
    permissions: [
      'identity.members.read',
      'identity.members.invite',
      'identity.members.manage',
    ],
    memberships: [
      {
        tenantId: '01a27706-8e3f-79dc-a122-aa30cf2bd402',
        tenantName: 'Acme',
        role: 'Admin',
      },
    ],
    impersonation: null,
    ...overrides,
  }
}

export const anonymousSession: SessionResponse = {
  isAuthenticated: false,
  setupRequired: false,
  user: null,
  tenant: null,
  permissions: [],
  memberships: [],
  impersonation: null,
}
