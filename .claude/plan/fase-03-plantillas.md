# Plan F3 · Plantillas

> Borrador para aprobación. La implementación empieza solo con tu "autorizado".

## Context

F2 quedó cerrada en `dev` (b1d1670). Desde F2 hay API keys, OAuth con CIMD, `/mcp` stateless con MRTR y Tasks, HybridCache con Redis, idempotencia y auditoría de uso. La única operación de producto es `GetIntegrationIdentity`.

F3 agrega el primer módulo funcional (sección F3 de `00-plan-maestro.md`). Incluye plantillas Liquid versionadas, un motor Fluid en sandbox, vista previa, imágenes alojadas y el contrato `ITemplatesApi` que usará F4 para enviar. F6 puede avanzar en paralelo.

**Resultado esperado:**
1. Un Editor crea una plantilla, edita el asunto, el HTML y el texto con variables, y ve la vista previa en vivo.
2. El Editor sube imágenes, publica la versión 1, sigue editando un borrador nuevo y consulta el historial.
3. Un Viewer solo consulta. Una integración con API key o un agente MCP hacen lo mismo que el catálogo permite, con el mismo handler.
4. Todo queda aislado por tenant y auditado.

## Decisiones

| Tema | Decisión |
|---|---|
| Imágenes | **Amazon S3 + CloudFront** detrás de `IFileStorage` (`S3FileStorage`, AWSSDK.S3), en la misma cuenta de AWS que SES. El bucket de imágenes es **privado** (Block Public Access y "Bucket owner enforced") y solo CloudFront lo lee mediante OAC. Se sirve con un dominio propio (`media.<dominio>`). Un segundo bucket privado, sin distribución, queda listo para F6. En desarrollo se usa disco y la Api sirve la carpeta pública en `/media` (MinIO y LocalStack siguen fuera de alcance). Se descartó R2: solo es más barato por encima de 1 TB de imágenes al mes, sumaba otro proveedor y exigía un bucket público. Como `S3FileStorage` acepta un `ServiceUrl` opcional y el dominio es propio, se puede migrar a R2 copiando los objetos con las mismas claves y cambiando el DNS, sin tocar las URLs del HTML. |
| Publicar | Con **`templates.write`**, en la SPA, en REST y en MCP. Propuesta: `publish_template` pide confirmación MRTR porque cambia lo que enviará F4. |
| API pública | **Paridad con MCP.** Los casos del catálogo se marcan con `PublicIntegration`. Crear y publicar exigen `Idempotency-Key`. |
| Eliminar | **Archivar y reactivar.** Una plantilla archivada no se lista por defecto, no se edita y no sirve para envíos nuevos. Sus versiones se conservan. |
| Permisos | `templates.read` (Admin, Editor y Viewer) y `templates.write` (Admin y Editor). Ambos se pueden delegar a integraciones. |
| Permisos delegables | Hoy solo `identity.integration.read` es delegable y está fijo en el código de F2. Se generaliza con un mapa permiso → scope: `mcp:read` habilita las lecturas y `mcp:write` las escrituras. API keys: permisos elegidos ∩ permisos del creador. OAuth: permisos del rol ∩ scopes concedidos. |
| Modelo de render | Un `JsonObject` con `contact`, `tenant`, `unsubscribe_url` y `custom`. Fluid 3 mapea `System.Text.Json.Nodes` sin registrar tipos CLR, así que no hay `ConfigureMemberAccess` ni objetos .NET dentro del sandbox. |
| Codificación | El HTML se renderiza con `HtmlEncoder.Create(UnicodeRanges.All)`: las variables (datos de contactos, es decir, de terceros) salen codificadas salvo con `raw`. El asunto y el texto se renderizan sin codificar. El asunto renderizado convierte los saltos de línea en espacios. |
| Variables | El catálogo `TemplateVariables` incluye `contact.email`, `contact.first_name`, `contact.last_name`, `tenant.name`, `unsubscribe_url` y `custom.*` (cualquier clave). Las variables locales (`assign`, `capture`, `for`) no cuentan como desconocidas. Una desconocida es advertencia en la vista previa y error al publicar. |
| Versionado | Hay un borrador como máximo por plantilla y es editable. Publicar lo congela y lo marca como versión vigente. Editar una plantilla publicada crea el borrador `n+1`. Restaurar una versión copia su contenido al borrador. |
| Guardar | El borrador se guarda solo si su sintaxis es válida (400 con línea y columna, según `email-templates`). Lleva un token de concurrencia (`xmin`) obligatorio, y si otra persona guardó antes responde 409. |
| Caché | Se cachea en memoria (L1) el `IFluidTemplate` parseado de las versiones publicadas, que son inmutables. Va envuelto en un tipo `sealed` con `[ImmutableObject(true)]` y `HybridCacheEntryFlags.DisableDistributedCache`, porque no es serializable. Clave `templates:parsed:{tenantId}:{versionId}`. Los borradores se parsean siempre. |
| Auditoría | El diff del interceptor omite el contenido (`[AuditIgnore]` en HTML, texto y datos de ejemplo). Las acciones de negocio registran el número de versión y el hash SHA-256 del contenido. |
| CSP | La vista previa usa `<iframe sandbox="" srcdoc>` y hereda la CSP de la SPA. `img-src` pasa de `'self' data:` a `'self' data: https:` para mostrar las imágenes del CDN y las externas. Los scripts siguen bloqueados. |
| Imágenes archivadas | Archivar una imagen la oculta de la biblioteca, pero el objeto sigue público porque los correos enviados la referencian. El borrado físico llega con la retención de F8. |
| Cuota de imágenes | Hay un límite de bytes por tenant (Options) para evitar que el CDN se use como alojamiento gratuito. |
| Enviar prueba | Pasa a **F4**: necesita dominio de envío, cuota y supresión. |
| `TemplatePublished` | Se crea cuando exista su primer consumidor, como pasó con `IIdentityApi` en F1. `ITemplatesApi` sí se entrega, porque F4 lo necesita y el plan maestro lo incluye en F3. |
| Worker | Sin cambios en F3. F4 registra `TemplatesModule` en el Worker para renderizar al enviar. |

## Contratos

| Ruta u operación | Caso de uso | Permiso | Canal |
|---|---|---|---|
| `GET /api/v1/templates` | `ListTemplates` (cursor, búsqueda, estado) | `templates.read` | SPA, REST público, `list_templates` |
| `POST /api/v1/templates` | `CreateTemplate` (crea el borrador v1) | `templates.write` | SPA, REST público con `Idempotency-Key`, `create_template` |
| `GET /api/v1/templates/{id:guid}` | `GetTemplate` (metadatos, borrador, publicada y token) | `templates.read` | SPA, REST público, `get_template` |
| `PUT /api/v1/templates/{id:guid}` | `UpdateTemplate` (nombre, descripción y borrador) | `templates.write` | SPA, REST público, `update_template` |
| `POST /api/v1/templates/{id:guid}/publish` | `PublishTemplate` | `templates.write` | SPA, REST público con `Idempotency-Key`, `publish_template` (MRTR) |
| `POST /api/v1/templates/{id:guid}/preview` | `RenderTemplatePreview` (borrador o versión, con datos de ejemplo) | `templates.read` | SPA, REST público, `render_template_preview` |
| `POST /api/v1/templates/preview` | `PreviewTemplateSource` (contenido sin guardar y diagnósticos) | `templates.write` | SPA, con rate limit por usuario |
| `DELETE /api/v1/templates/{id:guid}/draft` | `DiscardTemplateDraft` | `templates.write` | SPA |
| `GET /api/v1/templates/{id:guid}/versions` y `/{versionId:guid}` | `ListTemplateVersions`, `GetTemplateVersion` | `templates.read` | SPA |
| `POST /api/v1/templates/{id:guid}/versions/{versionId:guid}/restore` | `RestoreTemplateVersion` | `templates.write` | SPA |
| `POST /api/v1/templates/{id:guid}/archive` y `/unarchive` | `ArchiveTemplate`, `UnarchiveTemplate` | `templates.write` | SPA |
| `POST /api/v1/templates/assets` (multipart) | `UploadTemplateAsset` | `templates.write` | SPA |
| `GET /api/v1/templates/assets`, `DELETE /api/v1/templates/assets/{id:guid}` | `ListTemplateAssets`, `ArchiveTemplateAsset` | `read` / `write` | SPA |
| `GET /media/{**key}` | Archivos públicos con `Storage:Provider=Local` | Anónimo | Solo desarrollo y compose local |
| Resource `template://{id}` | Versión publicada (asunto, HTML, texto y variables) | `templates.read` + `mcp:read` | MCP |
| Prompt `draft_template(goal, tone)` | Guía estática con las variables permitidas y las reglas del sandbox | `templates.write` + `mcp:write` | MCP |
| `ITemplatesApi` | `GetPublishedAsync(templateId)` y `RenderAsync(versionId, TemplateRenderModel)` | Interno | Lo consume F4 |

## Orden de construcción

Cada bloque compila y deja sus tests en verde. Los commits van por bloque en `dev`. Cada caso de uso sigue `feature-workflow` y cierra con `slice-compliance` + `security-audit`.

### B1 · Almacenamiento de archivos (`Infrastructure/Storage`)
- `IFileStorage` con dos almacenes:
  - `FileStore.Public`: bucket privado servido por el CDN;
  - `FileStore.Private`: bucket privado sin CDN;
  - operaciones `UploadAsync(store, key, stream, contentType, cacheControl)`, `OpenReadAsync`, `DeleteAsync`, `GetPublicUrl(key)` (solo el almacén público, arma la URL con el dominio del CDN) y `GetDownloadUrlAsync` (solo el privado, URL prefirmada).
- `S3FileStorage`:
  - guarda `Content-Type`, `Cache-Control: public, max-age=31536000, immutable` y `Content-Disposition: inline` como metadatos del objeto, que CloudFront reenvía;
  - no usa ACL, porque el acceso público lo da CloudFront y no el bucket;
  - el `ServiceUrl` opcional queda para un proveedor S3-compatible futuro;
  - el SDK de AWS solo se usa en esta clase.
- `LocalFileStorage`: raíz configurable. La carpeta pública la sirve la Api en `/media` con `nosniff`, `Content-Security-Policy: sandbox` y caché inmutable, solo si `Provider=Local`.
- Options validadas al arrancar: `Storage:Provider` (`Local` | `S3`), `Storage:Public:{Bucket,BaseUrl}`, `Storage:Private:Bucket`, `Storage:S3:{Region,ServiceUrl}` y `Storage:Media:{MaxBytes,MaxBytesPerTenant}`. Las credenciales vienen de la cadena estándar de AWS (variables `AWS_*`) y nunca de la configuración de la aplicación.
- AppHost: parámetro `storage-provider` (`Local` por defecto), volumen de la Api en el compose, variables `${STORAGE_*:-}` y `${AWS_*:-}`, y `/media` en el proxy de Vite.
- Tests: `LocalFileStorage` (subir, leer, borrar, clave fuera de la raíz rechazada) y contrato de `S3FileStorage` con un `HttpMessageHandler` falso. El contrato verifica bucket, clave y cabeceras, y que no se envíe `x-amz-acl`.

### B2 · Permisos delegables a integraciones (`Modules/Identity`)
- `PermissionDelegation`: mapa permiso → scope (`identity.integration.read` y `templates.read` → `mcp:read`; `templates.write` → `mcp:write`).
- `CreateApiKey`: el validador acepta permisos delegables, no solo `IntegrationRead`.
- OAuth: `OAuthEndpoints` calcula los permisos de la conexión como permisos del rol ∩ scopes. `OAuthAuthentication` emite los claims de los permisos cuyo scope esté en el token y en la conexión. La autorización exige al menos un permiso delegable.
- SPA: el diálogo de API key permite elegir varios permisos (solo los que tiene quien la crea). El consentimiento muestra qué permite cada scope.
- Tests: matriz scope × permiso, una API key con `templates.read` no puede escribir y un token `mcp:read` no ve tools de escritura.

### B3 · Módulo Templates: entidades y migración (`Modules/Templates`)
- `TemplatesModule`, `Contracts/TemplatesPermissions` (`templates.read`, `templates.write`), asignación en `RolePermissions` y `ITemplatesApi`.
- `Template` (`ITenantOwned`, `IAuditable`, `xmin`): `Name` (único por tenant), `Description`, `Status` (`Active` | `Archived`), `PublishedVersionId` y `DraftVersionId`.
  - Métodos con `Result`: `Create`, `SaveDraft`, `Publish(now, userId)`, `DiscardDraft`, `RestoreVersion`, `Archive` y `Unarchive`.
  - Errores en `TemplateErrors`.
- `TemplateVersion` (`ITenantOwned`): `Number`, `Status` (`Draft` | `Published`), `Subject`, `Html`, `Text?`, `SampleData` (jsonb), `Variables` (detectadas), `PublishedAt` y `PublishedBy`. Una publicada no cambia.
- `TemplateAsset` (`ITenantOwned`, `IAuditable`): clave de almacenamiento (token aleatorio de 128 bits, sin tenantId), URL pública, nombre original (solo para mostrar), content type, tamaño y `ArchivedAt`.
- Migración `AddTemplates`:
  - nombre único `(tenant_id, name)`;
  - número único `(tenant_id, template_id, number)`;
  - índice único parcial de un borrador por plantilla;
  - listado `(tenant_id, status, updated_at)`;
  - sin particiones, porque el volumen es bajo.
- Tests unitarios de cada transición, incluidas las inválidas (archivada, sin borrador, publicar dos veces).

### B4 · Motor de plantillas
- `TemplateRenderer` (singleton):
  - comparte `FluidParser` y `TemplateOptions` (`TemplateOptionsBuilder`): `MaxRecursion` 20, `MaxSteps` 100 000, `MaxOutputSize` 1 MB, `MaxCollectionSize` 10 000, cultura `es-CO` y zona UTC;
  - deja el file provider nulo, así que no hay `include` ni `render`;
  - crea un `TemplateContext` nuevo por render, con un plazo de 2 s enlazado al `CancellationToken`;
  - limita la longitud de la fuente antes de parsear, como recomienda la guía de seguridad de Fluid.
- `TemplateAnalyzer` (`AstVisitor`): reúne las rutas de variables, descarta las locales y las compara con `TemplateVariables`. Los diagnósticos llevan parte (asunto, HTML o texto), línea y columna (`ParseException.Position`).
- Reglas de contenido: `<script` o `javascript:` → error al publicar. HTML de más de 100 KB → advertencia (Gmail recorta los mensajes de más de 102 KB). Sin `unsubscribe_url` → advertencia, que será obligatoria en campañas (F7).
- Caché L1 de las versiones publicadas (ver Decisiones). Un test comprueba que dos renders reutilizan la misma instancia.
- Tests: bucle o rango enorme, salida gigante y recursión cortan sin colgar; un miembro inexistente devuelve vacío; `<b>` en `contact.first_name` sale codificado en HTML y literal en texto; con `raw` sale sin codificar; un asunto con salto de línea se aplana.

### B5 · Casos de uso de plantillas
- `CreateTemplate`, `ListTemplates`, `GetTemplate`, `UpdateTemplate`, `PublishTemplate`, `DiscardTemplateDraft`, `ListTemplateVersions`, `GetTemplateVersion`, `RestoreTemplateVersion`, `ArchiveTemplate` y `UnarchiveTemplate`. Cada uno es un archivo con Request, Validator, Handler y Map, y hace un solo `SaveChangesAsync`.
- Límites del validador: nombre ≤ 200, descripción ≤ 1000, asunto ≤ 500, HTML ≤ 512 KiB, texto ≤ 256 KiB, datos de ejemplo JSON ≤ 32 KiB con profundidad ≤ 10.
- Auditoría de negocio: `templates.template.created`, `templates.template.published` (versión y hash), `templates.template.archived`, `templates.template.unarchived`, `templates.draft.discarded` y `templates.version.restored`.
- Endpoints públicos con `PublicIntegration` según la tabla de contratos.
- Integración: matriz Admin/Editor/Viewer × endpoints (2xx/403), otro tenant → 404, conflicto de nombre → 409, concurrencia → 409, sintaxis inválida → 400 con línea y columna, publicar con variable desconocida → 400, idempotencia de crear y publicar, y efecto en BD + auditoría.

### B6 · Vista previa
- `RenderTemplatePreview` renderiza el borrador o una versión con los datos de ejemplo guardados o enviados. `PreviewTemplateSource` renderiza contenido sin guardar y siempre responde 200 con diagnósticos (si hay errores, no trae el render).
- Datos de ejemplo por defecto: un contacto ficticio, el nombre real del tenant y `unsubscribe_url` = `#`.
- Policy de rate limit `TemplatePreview` por usuario y credencial (Redis, como `IntegrationLimits`).
- Tests: diagnósticos, límite 429, Viewer sin acceso a `PreviewTemplateSource` y render igual al de `ITemplatesApi`.

### B7 · Imágenes de plantillas
- `UploadTemplateAsset` (multipart):
  - solo PNG, JPEG, GIF y WebP, validados por firma del archivo y no por la extensión ni el content type del cliente (sin SVG);
  - tamaño máximo y cuota por tenant;
  - clave generada en el servidor y respuesta con la URL pública.
- `ListTemplateAssets` (cursor) y `ArchiveTemplateAsset`.
- `.DisableAntiforgery()` con justificación: el `CsrfProtectionMiddleware` propio ya protege las peticiones con cookie. Un test comprueba el rechazo cross-site en la subida.
- Auditoría: `templates.asset.uploaded` y `templates.asset.archived`.
- Integración con `LocalFileStorage`: subida válida, tipo no permitido (400), SVG renombrado a `.png` (400), tamaño o cuota excedidos (400), otro tenant (404) y cabeceras de `/media`.

### B8 · `ITemplatesApi`
- `GetPublishedAsync(templateId)` → versión vigente o error (no existe, archivada o sin publicar).
- `RenderAsync(versionId, TemplateRenderModel)` → asunto, HTML y texto. El nombre del tenant se resuelve con `ITenantsApi`.
- Tests de integración desde un scope con tenant, incluido el aislamiento: una versión de otro tenant no se encuentra.

### B9 · MCP
- `Modules/Templates/Mcp/TemplatesTools.cs`:
  - `list_templates`, `get_template` y `render_template_preview` (`ReadOnly`);
  - `create_template` y `update_template` (`Idempotent` en update);
  - `publish_template` con `McpConfirmation.ConfirmAsync`: el mensaje dice qué versión de qué plantilla se publica;
  - todas reutilizan el handler y marcan `mcp.operation` para la auditoría de uso;
  - el contenido devuelto se trata como dato de terceros.
- `TemplatesResources.cs` (`template://{id}`) y `TemplatesPrompts.cs` (`draft_template`), registrados con `WithResources` y `WithPrompts`. `AddAuthorizationFilters` ya aplica `[Authorize]` a resources y prompts (verificado en la documentación del SDK 2.4).
- Tests con `McpClient`: cada tool con y sin scope, `publish_template` sin confirmación → `input_required`, mismo resultado por REST y por MCP, resource y prompt.

### B10 · Frontend (`src/Web/src/modules/templates`)
- Rutas:
  - `_app/templates/index.tsx`: tabla con búsqueda y estado en la URL, y un diálogo para crear;
  - `_app/templates/$templateId.tsx`: editor;
  - ambas con `requirePermission(templates.read)` y una entrada "Plantillas" en la navegación.
- Editor:
  - pestañas Asunto, HTML (CodeMirror con `lang-html` + `lang-liquid`), Texto y Datos de ejemplo (JSON);
  - guardar borrador, con aviso de cambios sin guardar (`useBlocker`) y un toast si hay conflicto 409;
  - publicar con un diálogo de confirmación, y descartar el borrador.
- Vista previa:
  - `<iframe sandbox="" srcDoc>` con ancho de escritorio (600 px) o móvil (375 px), el asunto renderizado y la pestaña de texto;
  - render en vivo con debounce de 600 ms;
  - la lista de diagnósticos lleva a la línea del editor.
- Historial en un `Sheet`: versiones, quién publicó y cuándo, vista de solo lectura y "Restaurar como borrador".
- Imágenes: un diálogo con biblioteca y subida que inserta `<img src alt>` en el cursor.
- Archivar y reactivar con `ConfirmAction`. El Viewer ve el editor en solo lectura, sin acciones (`<Can>`).
- CSP: `img-src` en `SecurityHeadersMiddleware`.
- El editor se carga diferido (`autoCodeSplitting`) para no agrandar el paquete principal.
- Vitest + MSW:
  - tabla vacía y con error;
  - crear con 400 en un campo;
  - editor: guardar, 409 y diagnósticos;
  - el iframe tiene `sandbox=""` exacto;
  - publicar;
  - selector de imágenes;
  - permisos del diálogo de API key.

### B11 · E2E (Playwright)
1. El Admin crea una plantilla con `{{ contact.first_name }}`, ve la vista previa, publica la v1, edita, publica la v2, revisa el historial y restaura la v1 como borrador.
2. El Admin sube una imagen, la inserta y la ve en la vista previa.
3. Un Viewer ve la plantilla en solo lectura, sin publicar ni archivar.
4. Archivar oculta la plantilla del listado por defecto y reactivarla la devuelve.

### B12 · Documentación, skills y entrega
| Archivo | Cambio |
|---|---|
| `email-templates` | Modelo `JsonObject` en lugar de `ConfigureMemberAccess`, reglas de codificación, estados, archivar, diagnósticos, vista previa en dos endpoints, caché solo L1, CSP |
| `file-storage` (general) | Almacén público (bucket privado detrás de un CDN con control de acceso al origen) y almacén privado (URL prefirmada), URL de CDN, sin ACL, cuota y firma del archivo. Sin mencionar email |
| `email-domain` | `TemplateAsset`, estados de `Template` y `TemplateVersion`, `TemplatePublished` diferido |
| `email-mcp-catalog` | `publish_template`, prompt con permiso y paridad REST |
| `authorization`, `mcp-server`, `caching` | Permisos delegables por scope; `WithResources`/`WithPrompts`; entradas solo L1 para objetos inmutables no serializables |
| `CLAUDE.md`, plan maestro | Operaciones públicas de F3; CloudFront y el dominio del CDN en la infraestructura de F10 (S3 ya figura en el stack) |
| CI | Sin jobs nuevos: los E2E de F3 corren en el job existente con `Provider=Local` |

## Archivos críticos

| Archivo | Acción |
|---|---|
| `src/Core/Infrastructure/Storage/**` | Nuevos: `IFileStorage`, `S3FileStorage`, `LocalFileStorage`, Options y extensiones |
| `src/Core/Modules/Templates/**` | Nuevo módulo: entidades, casos de uso, motor, `Mcp/` y `Contracts/` |
| `src/Core/Modules/Identity/{RolePermissions,CreateApiKey,OAuthEndpoints,OAuthAccess}.cs` + `PermissionDelegation.cs` | Permisos de plantillas y delegación por scope |
| `src/Core/Infrastructure/Http/SecurityHeadersMiddleware.cs` | `img-src` |
| `src/Api/Program.cs`, `src/AppHost/AppHost.cs`, `src/Web/vite.config.ts` | Composición, almacenamiento, `/media` y tools, resources y prompts |
| `src/Core/Infrastructure/Persistence/Migrations/*_AddTemplates.cs` | Migración generada |
| `src/Web/src/modules/templates/**`, `src/Web/src/routes/_app/templates/**`, `src/Web/e2e/templates*.spec.ts` | Pantallas y E2E |
| `src/Web/src/modules/identity/components/api-keys.tsx`, `src/Web/src/routes/_app/oauth/consent.tsx` | Permisos delegables |

**Se reutiliza:**
- `Result`, `WithValidation`, `CursorPage`, `PublicIntegration` e `IdempotencyMiddleware`;
- `McpConfirmation`, `UsageMiddleware`, `IntegrationLimits` y `AddPlatformCache`;
- `ApiFactory` con usuarios por rol, API keys y `McpClient` de `McpHarnessTests`;
- `ConfirmAction`, `PageHeader`, `form-fields`, `customFetch`/`toFieldErrors` y `<Can>`.

## Despliegue

1. MigrationService aplica `AddTemplates`.
2. Local (`aspire run` y compose): `Storage:Provider=Local`, archivos en disco y `/media` servido por la Api. No hace falta nada externo.
3. Producción (S3 + CloudFront, en la cuenta de AWS de SES):
   - crea el bucket de imágenes con Block Public Access activo y propiedad "Bucket owner enforced";
   - crea una distribución de CloudFront con ese bucket como origen (no como endpoint de sitio web) y un OAC con firma `sigv4`. La política del bucket permite `s3:GetObject` solo a `cloudfront.amazonaws.com`, con `AWS:SourceArn` igual al ARN de la distribución;
   - agrega una política de cabeceras de respuesta con `nosniff`;
   - configura el dominio propio (`media.<dominio>`, distinto del de la app y sin cookies) con un certificado de ACM en `us-east-1` y un registro CNAME en el DNS actual;
   - usa precios por uso: el nivel gratuito permanente incluye 1 TB de salida y 10 millones de peticiones al mes;
   - crea el bucket privado sin distribución;
   - crea un usuario o rol de IAM para la Api con `s3:PutObject`, `s3:GetObject` y `s3:DeleteObject` limitados a esos dos buckets;
   - define `STORAGE_PROVIDER=S3`, `STORAGE_S3_REGION`, `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY`, `STORAGE_PUBLIC_BUCKET`, `STORAGE_PUBLIC_BASE_URL` y `STORAGE_PRIVATE_BUCKET`.
4. Las API keys y conexiones OAuth de F2 conservan sus permisos. Para usar plantillas se crea una key nueva o se vuelve a autorizar el agente con `mcp:write`.

## Verificación (definición de terminado de F3)

1. `dotnet build` con 0 warnings; `dotnet ef migrations has-pending-model-changes` sin cambios; `dotnet test --solution Email.slnx` en verde.
2. `npm run api:generate` sin diferencias; typecheck, lint, format, `npm test` y `npm run build`.
3. `aspire run`: crear, editar, previsualizar, subir una imagen y publicar. Los registros quedan en `audit_entries` y `api_request_log` (REST público y MCP).
4. El documento `/public/openapi/public.json` incluye los endpoints de plantillas de la tabla y ninguno de los exclusivos de la SPA.
5. `npm run test:e2e` contra `aspire run` y contra el compose local.
6. Prueba manual contra un bucket y una distribución de prueba en AWS:
   - una imagen subida se ve por el CDN con `Content-Type`, `Cache-Control` y `nosniff` correctos;
   - la URL directa del bucket responde 403;
   - una clave inexistente no revela el listado;
   - el bucket privado solo responde con URL prefirmada.
7. `slice-compliance` sin ❌ por caso de uso, y una `security-audit` dedicada al sandbox de Liquid, la codificación, el iframe y la CSP, las subidas y el CDN, y la delegación de permisos.
8. PR `dev` → `main` con CI y CodeQL en verde.

## Riesgos y puntos abiertos

| # | Punto | Mitigación |
|---|---|---|
| 1 | Sin LocalStack ni MinIO, CI no ejercita el SDK contra un S3 real | Contrato de peticiones en tests y prueba manual en AWS (verificación 6) |
| 2 | La prueba manual necesita la cuenta de AWS antes de F4 | Si no está lista al cerrar F3, la verificación 6 pasa al inicio de F4, que de todos modos necesita AWS para SES |
| 3 | HybridCache con `[ImmutableObject(true)]` y sin L2 debe guardar la instancia sin serializar | Test de identidad en B4. Si no, se parsea siempre (es barato) y se mide |
| 4 | El `AstVisitor` puede dar falsos positivos con variables locales (`for`, `capture`, `tablerow`) | Tests por cada etiqueta. Una variable desconocida solo bloquea al publicar |
| 5 | `img-src https:` amplía la CSP de la SPA | Solo imágenes; los scripts siguen en `'self'`. El iframe no tiene `allow-scripts` ni `allow-same-origin` |
| 6 | CDN usado como alojamiento | Cuota por tenant, solo formatos raster validados por firma y URLs no enumerables. El OAC solo concede `s3:GetObject`, así que no hay listado |
| 7 | El volumen del compose puede no tener permisos de escritura para el usuario no root de la imagen de la Api | Se verifica en B1 con `aspire deploy --environment local`. Si falla, se ajusta la ruta o el propietario del volumen |
| 8 | Las URLs de las imágenes quedan absolutas en el HTML | Dominio propio del CDN: se puede cambiar de distribución o de proveedor sin cambiar las URLs |
| 9 | El paquete de CodeMirror pesa (Vite ya advierte del tamaño del paquete principal) | Ruta del editor con carga diferida |
| 10 | `publish_template` con MRTR agrega un paso para los agentes | Es la propuesta por defecto. Si la descartas, la tool queda sin confirmación hasta F4 |

## Desviaciones durante la implementación

| # | Bloque | Desviación | Motivo |
|---|---|---|---|
| 1 | B2–B3 | B2 y B3 se entregaron en un solo commit. | Los permisos de plantillas (B3) son los primeros delegables nuevos (B2). |
| 2 | B2 | `IntegrationPermissions` se llama `PermissionDelegation`. | La regla de arquitectura exige que toda clase `*Permissions` viva en `Contracts/`. |
| 3 | B2 | Si el consentimiento OAuth no deja ningún permiso delegable (por ejemplo, un Viewer con solo `mcp:write`), la autorización responde `access_denied` en vez de emitir un token vacío. | Un token sin permisos no sirve y confunde al cliente. |
| 4 | B5 | Los endpoints con `PublicIntegration` aceptan también la cookie de la SPA. El rate limit de la API, la `Idempotency-Key` y la auditoría de uso aplican solo a peticiones con `Bearer`. | La SPA y las integraciones comparten rutas, handler y contrato (una sola fuente de verdad). |
| 5 | B3–B5 | El token de concurrencia es `Template.Revision` (entero) en vez de exponer `xmin`. `xmin` sigue protegiendo las carreras (409). | Un entero estable en la API pública, en MCP y en la UI. |
| 6 | B5 | `sample_data` se guarda como `text` y no `jsonb` (segunda migración `TemplateSampleDataAsText`). | `jsonb` reordena las claves y pierde el formato que escribió la persona. |
| 7 | B5 | `IIdentityApi.GetDisplayNamesAsync` para mostrar quién publicó cada versión. | El historial lo necesita; Templates no lee tablas de Identity. |
| 8 | B6 | Las dos vistas previas devuelven el mismo `TemplatePreview`. `PreviewTemplateSource` solo valida tamaños: la sintaxis y los datos de ejemplo inválidos van en los diagnósticos con 200. | El editor llama en cada pausa de escritura y no debe mostrar errores 400. |
| 9 | B4 | La clave de caché es `templates:compiled:{tenantId}:{versionId}` (no `parsed`) y guarda la `CompiledTemplate` de las tres partes. | Una entrada por versión en vez de tres. |
| 10 | B7 | Los límites de imágenes están en `Templates:Assets` (`MaxFileBytes` 2 MB, `TenantQuotaBytes` 200 MB; tope multipart 10 MB), no en `Storage:Media`. | Son reglas del módulo, no del almacenamiento. |
| 11 | B1 | `GetDownloadUrlAsync` (URL prefirmada) se agrega con el primer caso de uso del almacén privado (F6). | Sin consumidor en F3. |
| 12 | B9 | `McpResults` (Infrastructure/Mcp) valida con el mismo `IValidator<T>` y serializa igual que la Api. | Las tools no pasan por el filtro de validación de los endpoints. |
| 13 | B10 | El asunto es un campo fijo sobre las pestañas HTML, Texto y Datos de ejemplo. | Se edita y se revisa siempre junto al contenido. |
| 14 | B10 | El editor se carga con `React.lazy` desde el índice del módulo, además de `autoCodeSplitting`. | Los loaders importan el índice del módulo y arrastraban CodeMirror al paquete principal (629 KB fuera del paquete principal). |
| 15 | B10 | `ApiError` expone `code` y `ConfirmAction` admite `variant="default"`; el layout `_app` usa todo el ancho con `staticData.wide`. | Detectar el 409 `templates.template.stale`, confirmar publicar sin estilo destructivo y dar espacio al editor con la vista previa. |
| 16 | B10 | El test de subida de imágenes verifica que el archivo llegue a la mutación en vez de interceptar el multipart con MSW. | Vitest no puede leer los bytes de un `Blob` de jsdom dentro de `FormData`; el contrato multipart lo cubren los tests de integración. |
| 17 | Verificación 6 | La prueba manual en AWS queda pendiente. | Según el riesgo 2, pasa al inicio de F4 si la cuenta de AWS no está lista. |
| 18 | B4 | `TemplateEngine` rechaza sin parsear una parte con más de 5.000 etiquetas Liquid, ubica solo 20 diagnósticos por tipo y parte y recorta los mensajes de Fluid a su primera línea. | Hallazgo de la `security-audit` de F3: 512 KB con unas 60.000 variables desconocidas costaban 5,3 s de CPU y 7,8 MB de diagnósticos por análisis, y crear o editar analiza dos veces. Ahora el máximo admitido tarda 12 ms. |

## Estado de la verificación (2026-12-16)

| # | Estado | Evidencia |
|---|---|---|
| 1 | ✅ | Build con 0 warnings; sin cambios de modelo pendientes; 260 tests (259 en verde, 1 omitido: `OAuthBrowserTests` requiere `E2E_OAUTH`). |
| 2 | ✅ | Cliente regenerado sin diferencias; typecheck, lint, format, 62 tests de Vitest y build. |
| 3 | ✅ | Cubierto por los tests de integración (auditoría y `api_request_log` por REST público y MCP) y en el compose local. |
| 4 | ✅ | `/public/openapi/public.json` del compose: identidad de la integración y las 6 operaciones de plantillas (listar, obtener, crear, editar, vista previa y publicar); ninguna exclusiva de la SPA. |
| 5 | ✅ | `npm run test:e2e` contra `aspire run`: 12 flujos en verde, 4 de ellos de plantillas. Contra el compose corre en CI al fusionar a `main` (el job solo se ejecuta en push a `main`; el compose local tiene datos propios y otro SuperAdmin). |
| 6 | ⏳ | Pendiente (desviación 17). |
| 7 | ✅ | `slice-compliance` sin ❌; `security-audit`: 1 hallazgo Medio corregido (desviación 18), dependencias sin vulnerabilidades. |
| 8 | ⏳ | PR #3 abierto con CI y CodeQL en verde; falta fusionarlo. El E2E contra el compose corre en CI con el push a `main`. |
