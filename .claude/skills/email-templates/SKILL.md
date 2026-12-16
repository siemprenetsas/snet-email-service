---
name: email-templates
description: Plantillas de email en Liquid (Fluid) ejecutadas en sandbox, con validación al guardar, versionado, caché del template parseado, vista previa renderizada en backend y editor CodeMirror en el frontend. Úsala al crear o cambiar cualquier cosa relacionada con plantillas, su renderizado o su editor.
---

# Plantillas de email (Fluid / Liquid)

## Cuándo usarla
- Al crear, editar, publicar o renderizar plantillas.
- Al tocar el motor (`TemplateEngine`), `ITemplatesApi.RenderAsync` o la vista previa.
- Al trabajar en el editor de plantillas del frontend o en sus imágenes.

## Modelo
- `Template` (activa o archivada) tiene como máximo **un borrador** editable y una **versión publicada vigente**. `Revision` aumenta con cada cambio y es el token de concurrencia que envían editar, publicar, descartar y restaurar (409 `templates.template.stale` si cambió).
- `TemplateVersion` (`Draft` → `Published`): asunto, HTML, texto opcional, datos de ejemplo (objeto JSON guardado como texto) y las variables que usa. Publicada es inmutable; las campañas y los mensajes referencian una **versión**, nunca la plantilla.
- Editar una plantilla publicada crea el borrador `n+1`; si el contenido no cambió no se crea. Descartar elimina el borrador (los números no se reutilizan). Restaurar copia una versión publicada al borrador. Archivar oculta la plantilla y bloquea editar y publicar; se reactiva.
- `TemplateAsset`: imagen en el almacén público (ver `file-storage`). Archivarla solo la quita de la biblioteca: los correos enviados la siguen mostrando.

## Reglas
1. Un solo motor: `TemplateEngine` (singleton) con las `TemplateOptions` del sandbox: `WithMaxRecursion(20)`, `WithMaxSteps(100_000)`, `WithMaxOutputSize(1_000_000)`, `WithMaxCollectionSize(10_000)`, cultura es-CO, UTC y `WithNow` del `TimeProvider`. Sin file provider: `include`, `render` y `from` no existen. Timeout de 2 s por render.
2. El modelo de render es un `JsonObject` con `contact`, `tenant`, `unsubscribe_url` y `custom` (`TemplateModel`). Nunca objetos .NET ni entidades: no hay `ConfigureMemberAccess`. Un miembro inexistente se renderiza vacío.
3. Codificación: el HTML se renderiza con `HtmlEncoder.Create(UnicodeRanges.All)` (las variables salen escapadas salvo con `raw`); asunto y texto, sin codificar. El asunto renderizado convierte los saltos de línea en espacios.
4. `TemplateEngine.Analyze(content)` parsea las tres partes y devuelve diagnósticos (`TemplateDiagnostic` con parte, código, línea y columna), las variables usadas y la plantilla compilada si la sintaxis es válida:
   - `syntax` (error): impide guardar. El validador lo reporta por parte (`subject`, `html`, `text`) con "HTML, línea X, columna Y: …".
   - `unknown_variable` y `unsupported_tag` (advertencias): se muestran al editar y **bloquean al publicar** (`PublishBlockers`). Las variables locales (`assign`, `capture`, `for`, `tablerow`, `increment`, `macro`) no cuentan.
   - `forbidden_content` (`<script`, `javascript:`): error al publicar.
   - `missing_unsubscribe` y `size` (> 100 KB, Gmail recorta): advertencias.
   - Costo acotado: el parseo no tiene límite propio en Fluid, así que una parte con más de `MaxTags` (5.000) etiquetas `{{`/`{%` es un error `syntax` sin parsear. Fluid corta además la recursión del parser en 200 niveles. Solo se ubican (línea y columna) los primeros `MaxLocatedDiagnostics` (20) diagnósticos por tipo y parte, y el resto se resume en uno. Los mensajes de Fluid se recortan a su primera línea.
5. Variables permitidas en `TemplateVariables`: `contact.email`, `contact.first_name`, `contact.last_name`, `tenant.name`, `unsubscribe_url` y `custom.*`. Agregar una implica actualizar `TemplateModel`, el autocompletado del editor y el prompt `draft_template`.
6. Caché: `CompiledTemplateCache` guarda en memoria (L1, `DisableDistributedCache`) la `CompiledTemplate` de las versiones **publicadas**, con clave `templates:compiled:{tenantId}:{versionId}`. Antes de leerla comprueba que la versión exista y esté publicada en el tenant. Los borradores se parsean siempre (ver `caching`).
7. Vista previa siempre en el backend, con un contacto ficticio, el nombre real del tenant, `unsubscribe_url = "#"` y encima los datos de ejemplo:
   - `RenderTemplatePreview` (`templates.read`, también API pública y MCP): una versión guardada.
   - `PreviewTemplateSource` (`templates.write`, solo SPA): contenido sin guardar; responde 200 siempre, con los diagnósticos y sin render si hay errores.
   - Ambas con la policy de rate limit `template-preview` por tenant y usuario o credencial.
8. Frontend: el HTML se muestra en `<iframe sandbox="" srcDoc>` (sin `allow-scripts` ni `allow-same-origin`), a 600 o 375 px. La CSP de la SPA permite `img-src 'self' data: https:` y el origen del almacén público para ver las imágenes.
9. Editor: CodeMirror (`@codemirror/lang-liquid` sobre `lang-html`, con autocompletado de las variables) en `src/modules/templates/components/code-editor.tsx`, cargado diferido. Vista previa en vivo con debounce de 600 ms; los diagnósticos llevan a su línea; aviso de cambios sin guardar con `useBlocker`.
10. Auditoría: el diff de entidades omite el contenido (`[AuditIgnore]` en HTML, texto y datos de ejemplo). Acciones de negocio: `templates.template.created`, `.published` (versión, número y hash SHA-256 del contenido), `.archived`, `.unarchived`, `templates.draft.discarded`, `templates.version.restored`, `templates.asset.uploaded` y `templates.asset.archived`.
11. Otros módulos usan solo `ITemplatesApi`: `GetPublishedAsync(templateId)` (falla si no existe, está archivada o sin publicar) y `RenderAsync(versionId, TemplateRenderModel)`.

## Ejemplo
```csharp
// Modules/Templates/PublishTemplate.cs (resumen)
TemplateVersion? draft = await db.LoadDraftAsync(template, ct);
if (draft is null) return template.IsArchived ? TemplateErrors.Archived : TemplateErrors.NoDraft;

IReadOnlyList<TemplateDiagnostic> blockers = TemplateEngine.Analyze(draft.Content).PublishBlockers;
if (blockers.Count > 0) return TemplateErrors.Invalid(blockers);

Result published = template.Publish(draft, clock.GetUtcNow(), tenant.UserId);
if (published.IsFailure) return published.Error;

audit.RecordBusiness("templates.template.published", nameof(Template), template.Id,
    new { VersionId = draft.Id, draft.Number, ContentHash = TemplateValidation.Hash(draft.Content) });
await outbox.SaveChangesAndFlushMessagesAsync(ct);
```

## Prohibido
- Razor u otro motor para plantillas de usuario.
- Registrar tipos .NET en el sandbox, `UnsafeMemberAccessStrategy` o un file provider.
- Pasar entidades de EF o servicios al `TemplateContext`.
- Renderizar la vista previa en el navegador o en un iframe con `allow-scripts`/`allow-same-origin`.
- Modificar una `TemplateVersion` publicada o reutilizar su número.
- Guardar el contenido de las plantillas en la auditoría.

## Verificación
- Unit: sintaxis inválida → diagnóstico con línea y columna; bucle desbocado o salida gigante → `templates.render.failed`; un miembro no permitido no devuelve datos; HTML escapado y asunto literal.
- Integración: 400 por parte al guardar con sintaxis inválida; 400 al publicar con una variable desconocida; 409 por revisión; render de `ITemplatesApi` igual a la vista previa con los mismos datos.
- Frontend: el iframe tiene `sandbox=""` exacto.
