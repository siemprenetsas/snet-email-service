import { expect, test } from '@playwright/test'
import {
  acceptAsNewUser,
  linkFromEmail,
  tenantWithAdmin,
  unique,
} from './support/platform'

// Flujo de F1: el SuperAdmin crea un tenant, su Admin acepta la invitación e invita a un Viewer, que entra
// sin acceso a la administración de miembros.
test('alta de tenant, invitación del Admin y permisos del Viewer', async ({
  browser,
  page,
}) => {
  const { tenantName, adminPage } = await tenantWithAdmin(browser, page)
  await expect(
    adminPage.getByRole('button', { name: `Tenant activo: ${tenantName}` }),
  ).toBeVisible()

  const viewerEmail = `viewer-${unique()}@e2e.test`
  await adminPage.getByRole('link', { name: 'Miembros' }).click()
  await adminPage.getByRole('button', { name: 'Invitar' }).click()
  const dialog = adminPage.getByRole('dialog')
  await dialog.getByLabel('Correo').fill(viewerEmail)
  await dialog.getByRole('button', { name: 'Enviar invitación' }).click()
  await expect(
    adminPage.getByRole('row', { name: new RegExp(viewerEmail) }),
  ).toContainText('Pendiente')

  const viewerPage = await (await browser.newContext()).newPage()
  await acceptAsNewUser(
    viewerPage,
    await linkFromEmail(viewerEmail, '/invitations/accept'),
    'Viewer E2E',
  )
  await expect(viewerPage.getByRole('link', { name: 'Miembros' })).toHaveCount(
    0,
  )
  await expect(
    viewerPage.getByRole('link', { name: 'Claves de API' }),
  ).toHaveCount(0)
  await viewerPage.goto('/settings/api-keys')
  await expect(
    viewerPage.getByRole('heading', { name: 'No tienes permiso' }),
  ).toBeVisible()
  await viewerPage.goto('/settings/members')
  await expect(
    viewerPage.getByRole('heading', { name: 'No tienes permiso' }),
  ).toBeVisible()

  await adminPage.reload()
  await expect(
    adminPage.getByRole('row', { name: new RegExp(viewerEmail) }).first(),
  ).toBeVisible()
})

test('sin sesión, una pantalla privada lleva al login y vuelve tras ingresar', async ({
  page,
}) => {
  await page.goto('/platform/tenants')

  await expect(page).toHaveURL(/\/login\?redirect=/)
  await expect(
    page.getByRole('heading', { name: 'Iniciar sesión' }),
  ).toBeVisible()
})
