import { describe, expect, it } from 'vitest'
import { makeSession } from '@/test/session'
import {
  Permissions,
  hasPermission,
  requirePermission,
  safeRedirect,
} from './permissions'

describe('safeRedirect', () => {
  it.each(['/', '/settings/members', '/platform/tenants?cursor=abc'])(
    'acepta la ruta local %s',
    (path) => {
      expect(safeRedirect(path)).toBe(path)
    },
  )

  it.each([
    'https://malicioso.test',
    '//malicioso.test',
    '/\\malicioso.test',
    'javascript:alert(1)',
    '/\t/malicioso.test',
    '/\n/malicioso.test',
    '/\u0000/malicioso.test',
    '',
    undefined,
    42,
  ])('rechaza %s y usa la ruta por defecto', (value) => {
    expect(safeRedirect(value)).toBe('/')
  })
})

describe('permisos', () => {
  it('hasPermission consulta los permisos de la sesión', () => {
    const session = makeSession({ permissions: [Permissions.membersRead] })

    expect(hasPermission(session, Permissions.membersRead)).toBe(true)
    expect(hasPermission(session, Permissions.membersManage)).toBe(false)
  })

  it('requirePermission redirige a /forbidden sin el permiso', () => {
    const context = { auth: makeSession({ permissions: [] }) }

    expect(() => requirePermission(context, Permissions.membersRead)).toThrow()
    try {
      requirePermission(context, Permissions.membersRead)
    } catch (error) {
      expect(error).toMatchObject({ options: { to: '/forbidden' } })
    }
  })

  it('requirePermission deja pasar con el permiso', () => {
    const context = { auth: makeSession() }

    expect(() =>
      requirePermission(context, Permissions.membersRead),
    ).not.toThrow()
  })
})
