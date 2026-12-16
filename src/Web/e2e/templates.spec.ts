import { expect, test, type Page } from '@playwright/test'
import {
  acceptAsNewUser,
  linkFromEmail,
  tenantWithAdmin,
  unique,
} from './support/platform'

// Flujos de F3: plantillas con versiones, imágenes, permisos de lectura y archivo.

// PNG de 1×1 px.
const png = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
  'base64',
)

async function createTemplate(page: Page, name: string) {
  await page.getByRole('link', { name: 'Plantillas' }).click()
  await page.getByRole('button', { name: 'Crear plantilla' }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Nombre').fill(name)
  await dialog.getByRole('button', { name: 'Crear y editar' }).click()
  await expect(page.getByRole('heading', { name })).toBeVisible()
}

// CodeMirror cierra llaves al teclear: el contenido se reemplaza insertando el texto completo.
async function replaceHtml(page: Page, html: string) {
  await page.getByRole('textbox', { name: 'HTML' }).click()
  await page.keyboard.press('ControlOrMeta+a')
  await page.keyboard.insertText(html)
}

async function publish(page: Page, version: number) {
  await page.getByRole('button', { name: 'Publicar' }).click()
  await page
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Publicar' })
    .click()
  await expect(
    page.getByText(`Publicaste la versión ${version}.`),
  ).toBeVisible()
}

const preview = (page: Page) => page.getByTitle('Vista previa del correo')

test('el Admin publica dos versiones y restaura la primera como borrador', async ({
  browser,
  page,
}) => {
  const { adminPage } = await tenantWithAdmin(browser, page)
  const name = `Bienvenida ${unique()}`
  await createTemplate(adminPage, name)
  await expect(preview(adminPage)).toHaveAttribute('srcdoc', /Hola Ana,/)
  await publish(adminPage, 1)

  await replaceHtml(
    adminPage,
    '<p>Hola {{ contact.first_name }}, versión dos.</p><a href="{{ unsubscribe_url }}">Salir</a>',
  )
  await expect(preview(adminPage)).toHaveAttribute(
    'srcdoc',
    /Hola Ana, versión dos\./,
  )
  await adminPage.getByRole('button', { name: 'Guardar' }).click()
  await expect(adminPage.getByText('Cambios guardados.')).toBeVisible()
  await publish(adminPage, 2)

  await adminPage.getByRole('button', { name: 'Historial' }).click()
  const history = adminPage.getByRole('dialog', {
    name: 'Historial de versiones',
  })
  const v1 = history.getByRole('listitem').filter({ hasText: 'v1' })
  await expect(
    history.getByRole('listitem').filter({ hasText: 'v2' }),
  ).toContainText('Vigente')
  await expect(v1).toContainText(/Publicada .* por Admin/)
  await v1.getByRole('button', { name: 'Restaurar como borrador' }).click()
  await adminPage
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Restaurar' })
    .click()
  await expect(
    adminPage.getByText('Restauraste la versión como borrador (v3).'),
  ).toBeVisible()
  await expect(adminPage.getByText('Publicada v2 · borrador v3')).toBeVisible()
  await expect(preview(adminPage)).toHaveAttribute(
    'srcdoc',
    /Escribe aquí tu mensaje\./,
  )
})

test('el Admin sube una imagen, la inserta y la ve en la vista previa', async ({
  browser,
  page,
  request,
}) => {
  const { adminPage } = await tenantWithAdmin(browser, page)
  await createTemplate(adminPage, `Con imagen ${unique()}`)

  await adminPage.getByRole('button', { name: 'Insertar imagen' }).click()
  const dialog = adminPage.getByRole('dialog', { name: 'Imágenes' })
  await dialog
    .getByLabel('Subir imagen')
    .setInputFiles({ name: 'logo.png', mimeType: 'image/png', buffer: png })
  await expect(dialog.getByAltText('logo.png')).toBeVisible()
  await dialog.getByRole('button', { name: 'Insertar', exact: true }).click()

  await expect(preview(adminPage)).toHaveAttribute(
    'srcdoc',
    /<img src="[^"]+\/media\/templates\/[^"]+\.png" alt="logo"/,
  )
  const src = (await preview(adminPage).getAttribute('srcdoc'))!.match(
    /<img src="([^"]+)"/,
  )![1]!
  const image = await request.get(src)
  expect(image.status()).toBe(200)
  expect(image.headers()['content-type']).toBe('image/png')
})

test('un Viewer ve la plantilla en solo lectura', async ({ browser, page }) => {
  const { adminPage } = await tenantWithAdmin(browser, page)
  const name = `Solo lectura ${unique()}`
  await createTemplate(adminPage, name)

  const viewerEmail = `viewer-${unique()}@e2e.test`
  await adminPage.getByRole('link', { name: 'Miembros' }).click()
  await adminPage.getByRole('button', { name: 'Invitar' }).click()
  const invite = adminPage.getByRole('dialog')
  await invite.getByLabel('Correo').fill(viewerEmail)
  await invite.getByRole('button', { name: 'Enviar invitación' }).click()
  const viewerPage = await (await browser.newContext()).newPage()
  await acceptAsNewUser(
    viewerPage,
    await linkFromEmail(viewerEmail, '/invitations/accept'),
    'Viewer E2E',
  )

  await viewerPage.getByRole('link', { name: 'Plantillas' }).click()
  await expect(
    viewerPage.getByRole('button', { name: 'Crear plantilla' }),
  ).toHaveCount(0)
  await viewerPage.getByRole('link', { name }).click()
  await expect(
    viewerPage.getByText('Tienes acceso de solo lectura a las plantillas.'),
  ).toBeVisible()
  await expect(preview(viewerPage)).toHaveAttribute('srcdoc', /Hola Ana,/)
  await expect(
    viewerPage.getByRole('button', { name: 'Publicar' }),
  ).toHaveCount(0)
  await expect(
    viewerPage.getByRole('button', { name: 'Archivar' }),
  ).toHaveCount(0)
  await expect(viewerPage.getByRole('button', { name: 'Guardar' })).toHaveCount(
    0,
  )
})

test('archivar oculta la plantilla del listado y reactivarla la devuelve', async ({
  browser,
  page,
}) => {
  const { adminPage } = await tenantWithAdmin(browser, page)
  const name = `Temporal ${unique()}`
  await createTemplate(adminPage, name)

  await adminPage.getByRole('button', { name: 'Archivar' }).click()
  await adminPage
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Archivar' })
    .click()
  // El aviso del editor; el toast dice «Plantilla archivada.».
  await expect(
    adminPage.getByText('Plantilla archivada', { exact: true }),
  ).toBeVisible()

  await adminPage.getByRole('link', { name: 'Plantillas' }).click()
  await expect(adminPage.getByRole('link', { name })).toHaveCount(0)
  await adminPage.getByLabel('Estado').click()
  await adminPage.getByRole('option', { name: 'Archivadas' }).click()
  await adminPage.getByRole('link', { name }).click()
  await adminPage.getByRole('button', { name: 'Reactivar' }).click()
  await expect(adminPage.getByText('Plantilla reactivada.')).toBeVisible()

  await adminPage.getByRole('link', { name: 'Plantillas' }).click()
  await expect(adminPage.getByRole('link', { name })).toBeVisible()
})
