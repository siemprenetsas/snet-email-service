import { expect, test } from '@playwright/test'
import {
  createTenant,
  memberPassword,
  signIn,
  tenantWithAdmin,
  unique,
} from './support/platform'

test('una persona con dos tenants cambia entre ellos', async ({
  browser,
  page,
}) => {
  const { tenantName, adminEmail, adminPage } = await tenantWithAdmin(
    browser,
    page,
  )

  // El mismo Admin es invitado a un segundo tenant y lo acepta con su cuenta (ya tiene sesión).
  const secondTenant = `E2E ${unique()}`
  await adminPage.goto(await createTenant(page, secondTenant, adminEmail))
  await adminPage.getByRole('button', { name: 'Aceptar invitación' }).click()
  const switcher = (name: string) =>
    adminPage.getByRole('button', { name: `Tenant activo: ${name}` })
  await expect(switcher(secondTenant)).toBeVisible()

  await switcher(secondTenant).click()
  await adminPage.getByRole('menuitem', { name: tenantName }).click()
  await expect(switcher(tenantName)).toBeVisible()

  // Al volver a ingresar con dos membresías, elige el tenant con el que trabaja.
  const fresh = await (await browser.newContext()).newPage()
  await signIn(fresh, adminEmail, memberPassword)
  await expect(
    fresh.getByRole('heading', { name: 'Elige un tenant' }),
  ).toBeVisible()
  await fresh.getByRole('button', { name: `Entrar a ${secondTenant}` }).click()
  await expect(
    fresh.getByRole('button', { name: `Tenant activo: ${secondTenant}` }),
  ).toBeVisible()
})
