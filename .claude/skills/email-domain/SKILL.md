---
name: email-domain
description: Glosario, módulos y modelo del dominio de la plataforma de envío de email (tenants, dominios de envío, plantillas, contactos, campañas, mensajes, eventos, supresiones). Úsala antes de crear o modificar cualquier entidad, módulo o caso de uso funcional del producto, para ubicarlo en el módulo correcto y usar los nombres y estados oficiales.
---

# Dominio de la plataforma de email

## Cuándo usarla
- Antes de crear una entidad, un módulo o un caso de uso del producto.
- Cuando dudes en qué módulo vive algo o qué contrato expone.
- Para nombrar estados, eventos y tablas con el vocabulario oficial.

## Glosario
| Término | Definición |
|---|---|
| Tenant | Organización cliente aislada. Toda entidad funcional es `ITenantOwned`. |
| SendingDomain | Dominio desde el que envía un tenant: compartido (de la plataforma) o propio verificado (DKIM/SPF/DMARC). |
| Template | Plantilla Liquid (asunto + HTML + texto) versionada. |
| Contact | Destinatario identificado por email normalizado, con estado de suscripción. |
| ContactList / Segment | Lista estática de contactos / filtro dinámico evaluado al enviar. |
| Campaign | Envío masivo de una versión de plantilla a listas o segmentos. |
| EmailMessage | Un correo individual a un destinatario (transaccional o de campaña). |
| DeliveryEvent | Evento del proveedor sobre un EmailMessage (entrega, rebote, queja, apertura, clic). |
| Suppression | Dirección a la que no se debe enviar (global o por tenant). |

## Módulos y entidades
| Módulo | Entidades (internal) | Contracts (públicos) |
|---|---|---|
| Tenants | Tenant, Plan | `ITenantsApi`, `TenantsPermissions`, `TenantCreated` |
| Identity | User, Membership, Invitation, SetupState, ApiKey, OAuthConnection | `IdentityPermissions`, `IIdentityApi` (nombres para mostrar de usuarios) |
| SendingDomains | SendingDomain | `ISendingDomainsApi` (resolver remitente verificado), `SendingDomainVerified` |
| Templates | Template, TemplateVersion, TemplateAsset | `ITemplatesApi` (obtener versión publicada, renderizar), `TemplatesPermissions`. `TemplatePublished` se crea con su primer consumidor |
| Contacts | Contact, ContactList, Segment | `IContactsApi` (resolver destinatarios por lotes), `ContactUnsubscribed` |
| Campaigns | Campaign, CampaignStats | `ICampaignsApi`, `CampaignScheduled`, `CampaignCompleted` |
| Sending | EmailMessage, DeliveryEvent | `ISendingApi` (enviar transaccional), `EmailDelivered`, `EmailBounced`, `EmailComplained` |
| Suppressions | Suppression | `ISuppressionsApi` (`IsSuppressedAsync`, `FilterSuppressedAsync`), `AddressSuppressed` |
| Audit | AuditEntry, `api_request_log` | `IAuditLog` (vive en Core.Shared, implementación aquí) |

## Estados
**Invitation:** `Pending → Accepted`; desde `Pending`: `Revoked` (la revoca un Admin) o `Expired` (7 días, calculado). Solo se acepta o revoca en `Pending`.

**Tenant:** `Active`, `Suspended` (no se puede seleccionar ni operar; la suspensión desde la UI llega en F9).

**Template:** `Active`, `Archived` (no se lista por defecto, no se edita ni sirve para envíos nuevos; se reactiva).

**TemplateVersion:** `Draft → Published`. Una plantilla tiene como máximo un `Draft`; la publicada vigente es inmutable y las anteriores se conservan.

**Campaign:** `Draft → Scheduled → Sending → Sent`. Desde `Scheduled`/`Sending`: `Paused` (reanudable), `Cancelled` (final). `Failed` si no se puede completar.

**EmailMessage:** `Queued → Sent → Delivered`. Desde `Sent`: `Bounced`, `Complained`; desde `Queued`: `Rejected` (rechazo del proveedor o supresión).

Las transiciones las protege la entidad con métodos que devuelven `Result` (ver `domain-entities`).

## Reglas
1. Ubica cada entidad en el módulo de la tabla. Un módulo nuevo requiere actualizar esta skill.
2. Accede a datos de otro módulo solo por su `I<Module>Api` o escuchando sus eventos de integración.
3. Nombra estados y eventos exactamente como arriba (enums en inglés).
4. `email_messages` y `delivery_events` son tablas **particionadas por mes** con retención configurable (ver `migrations`). Nunca agregues FKs entrantes a ellas.
5. Las estadísticas se leen de agregados (`CampaignStats`), nunca contando `delivery_events` en caliente.
6. El email del contacto se guarda normalizado (trim + minúsculas en dominio) y es único por tenant.

## Ejemplo
```csharp
// Modules/Campaigns/Campaign.cs
internal sealed class Campaign : Entity, ITenantOwned, IAuditable
{
    public Guid TenantId { get; private set; }
    public CampaignStatus Status { get; private set; } = CampaignStatus.Draft;
    public Guid TemplateVersionId { get; private set; }
    public DateTimeOffset? ScheduledAt { get; private set; }

    public Result Schedule(DateTimeOffset at, TimeProvider clock)
    {
        if (Status != CampaignStatus.Draft) return CampaignErrors.NotDraft;
        if (at <= clock.GetUtcNow()) return CampaignErrors.ScheduleInPast;
        Status = CampaignStatus.Scheduled;
        ScheduledAt = at;
        Raise(new CampaignScheduledDomainEvent(Id, at));
        return Result.Success();
    }
    // CreatedAt, CreatedBy, UpdatedAt, UpdatedBy: los llena el interceptor
}
```

## Prohibido
- Entidades del producto sin `TenantId` (salvo Tenant, Plan, User y Suppression global).
- Referenciar `Campaign`, `Contact`, etc. desde otro módulo.
- Consultas de reportes sobre tablas particionadas sin filtro de rango de fecha.

## Verificación
- La entidad está en el módulo correcto y usa los estados oficiales.
- Las transiciones inválidas devuelven `Result` con error, con test unitario por transición.
- Las consultas a `email_messages`/`delivery_events` filtran por fecha y tenant.
