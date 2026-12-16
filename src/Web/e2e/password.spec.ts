import { expect, test } from '@playwright/test'
import { linkFromEmail, login, tenantWithAdmin } from './support/platform'

test('olvidé mi contraseña: el enlace del correo permite elegir una nueva', async ({
  browser,
  page,
}) => {
  const { adminEmail } = await tenantWithAdmin(browser, page)
  const anonymous = await (await browser.newContext()).newPage()

  await anonymous.goto('/login')
  await anonymous
    .getByRole('link', { name: '¿Olvidaste tu contraseña?' })
    .click()
  await expect(
    anonymous.getByRole('heading', { name: 'Recupera tu contraseña' }),
  ).toBeVisible()
  await anonymous.getByLabel('Correo').fill(adminEmail)
  await anonymous.getByRole('button', { name: 'Enviar enlace' }).click()
  await expect(anonymous.getByText('Revisa tu correo')).toBeVisible()

  await anonymous.goto(await linkFromEmail(adminEmail, '/reset-password'))
  await anonymous.getByLabel('Nueva contraseña').fill('E2E-Contrasena-Nueva-1')
  await anonymous
    .getByLabel('Confirma la contraseña')
    .fill('E2E-Contrasena-Nueva-1')
  await anonymous.getByRole('button', { name: 'Cambiar contraseña' }).click()
  await expect(
    anonymous.getByRole('heading', { name: 'Iniciar sesión' }),
  ).toBeVisible()

  await login(anonymous, adminEmail, 'E2E-Contrasena-Nueva-1')
})

test('credenciales incorrectas muestran el error sin revelar si la cuenta existe', async ({
  page,
}) => {
  await page.goto('/login')
  await page.getByLabel('Correo').fill('nadie@e2e.test')
  await page.getByLabel('Contraseña').fill('Contrasena-Incorrecta-1')
  await page.getByRole('button', { name: 'Iniciar sesión' }).click()

  await expect(
    page.getByText('El correo o la contraseña no son correctos.'),
  ).toBeVisible()
})
