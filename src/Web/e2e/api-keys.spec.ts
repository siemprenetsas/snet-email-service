import { expect, test } from '@playwright/test'
import { tenantWithAdmin } from './support/platform'

test('un Admin genera una clave de uso externo y revoca el acceso', async ({
  browser,
  page,
  request,
}) => {
  const { adminPage, tenantName } = await tenantWithAdmin(browser, page)
  await adminPage.getByRole('link', { name: 'Claves de API' }).click()
  await adminPage.getByRole('button', { name: 'Crear clave' }).click()
  const dialog = adminPage.getByRole('dialog')
  await dialog.getByLabel('Nombre').fill('Integración E2E')
  await dialog.getByRole('button', { name: 'Generar clave' }).click()
  await expect(dialog.getByText('Guarda tu clave')).toBeVisible()
  const secret = await dialog.locator('code').innerText()
  const check = () =>
    request.get('/api/v1/identity/integration', {
      headers: { Authorization: 'Bearer ' + secret },
    })
  await dialog.getByRole('button', { name: 'Listo' }).click()
  await adminPage.reload()
  await expect(adminPage.getByText('Integración E2E')).toBeVisible()
  await expect(adminPage.getByText(secret)).toHaveCount(0)
  expect(await (await check()).json()).toMatchObject({
    tenantName,
    credentialType: 'api_key',
  })
  await adminPage.getByRole('button', { name: 'Revocar' }).click()
  await adminPage.getByRole('button', { name: 'Revocar acceso' }).click()
  await expect(adminPage.getByText('Revocada', { exact: true })).toBeVisible()
  expect((await check()).status()).toBe(401)
})
