---
name: email-sending
description: Envío de correos por la abstracción multi-proveedor IEmailSender (SES en producción, SMTP/Mailpit en desarrollo), con rate limit, reintentos, idempotencia, supresión y headers de desuscripción. Úsala al implementar o modificar cualquier código que envíe un email, transaccional o de campaña.
---

# Envío de email

## Cuándo usarla
- Al crear o cambiar un proveedor (`SesEmailSender`, `SmtpEmailSender`).
- Al escribir el handler de Wolverine que envía un `EmailMessage`.
- Al exponer el envío transaccional en la API pública o en MCP.

## Reglas
1. Envía **solo** a través de `IEmailSender` (Core.Infrastructure.Email). Nunca llames al SDK de AWS o a MailKit desde un módulo.
2. El proveedor se elige por configuración (`Email:Provider` = `Ses` | `Smtp`) con Options validadas al arrancar (ver `configuration`). Dev: `Smtp` → Mailpit. Prod: `Ses`.
3. El envío real ocurre en el Worker, en un handler de Wolverine (`SendEmailMessage`), nunca en el request HTTP (ver `background-messaging`).
4. Antes de enviar, consulta `ISuppressionsApi.IsSuppressedAsync`. Si está suprimido, marca el mensaje `Rejected` y no llames al proveedor.
5. Idempotencia: la API pública exige `Idempotency-Key`; el `EmailMessage.Id` (Guid v7) es la clave única. Si el mensaje ya está `Sent`, el handler termina sin reenviar.
6. Agrega siempre `List-Unsubscribe` (URL https + mailto) y `List-Unsubscribe-Post: List-Unsubscribe=One-Click` (RFC 8058) en correos de campaña.
7. Rechaza CR/LF en `Subject`, `From`, `Reply-To` y nombres de display (inyección de headers): valida en el `Validator` y vuelve a sanitizar en el proveedor.
8. SES: usa siempre el `ConfigurationSetName` del tenant/plataforma (activa tracking y publica eventos, ver `email-ses-events`) y envía `EmailTags` con `tenant_id` y `message_id`.
9. Rate limit por proveedor con Wolverine: `RateLimit` por tipo de mensaje + `MaximumParallelMessages` en la cola de envío. Los límites vienen de configuración.
10. Reintentos por tipo de error: transitorio (throttling, timeout, 5xx) → `RetryWithCooldown` y `ScheduleRetry`; permanente (dirección inválida, remitente no verificado) → marcar `Rejected` sin reintentar.
11. Registra `IAuditLog.RecordBusiness("sending.email.sent", ...)` solo en transaccionales; las campañas se auditan a nivel campaña (ver `auditing`).
12. **Correos del sistema** (invitaciones, restablecer contraseña): el caso de uso publica por el outbox `SendSystemEmail` (Core.Infrastructure.Email) y el Worker lo envía con `IEmailSender`, con reintentos para errores transitorios del SMTP. No pasan por `EmailMessage`, supresiones ni cuotas del tenant. Las plantillas van en código con HTML codificado (`IdentityEmails`) hasta que lleguen las plantillas Liquid (F3). Los enlaces usan `App:PublicBaseUrl` (`AppUrlOptions.Link`) y llevan los tokens en el fragmento (`#token=...`).

## Ejemplo
```csharp
// Core.Infrastructure.Email
public interface IEmailSender
{
    Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct);
}

internal sealed class SesEmailSender(IAmazonSimpleEmailServiceV2 ses, IOptions<SesOptions> options) : IEmailSender
{
    public async Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken ct)
    {
        var request = new SendEmailRequest
        {
            FromEmailAddress = email.From,
            Destination = new Destination { ToAddresses = [email.To] },
            ConfigurationSetName = options.Value.ConfigurationSet,
            EmailTags = [new MessageTag { Name = "message_id", Value = email.MessageId.ToString() }],
            Content = new EmailContent
            {
                Simple = new Message
                {
                    Subject = new Content { Data = email.Subject },
                    Body = new Body { Html = new Content { Data = email.Html }, Text = new Content { Data = email.Text } },
                    Headers = [.. email.Headers.Select(h => new MessageHeader { Name = h.Key, Value = h.Value })],
                },
            },
        };
        var response = await ses.SendEmailAsync(request, ct);
        return SendResult.Accepted(response.MessageId); // se guarda como ProviderMessageId
    }
}
```

```csharp
// Worker: política de la cola de envío
opts.Policies.ForMessagesOfType<SendEmailMessage>()
    .RateLimit(RateLimit.PerMinute(sendingOptions.MaxPerMinute));
opts.OnException<TransientEmailException>()
    .RetryWithCooldown(1.Seconds(), 5.Seconds()).Then.ScheduleRetry(1.Minutes(), 5.Minutes()).Then.MoveToErrorQueue();
```

## Prohibido
- Enviar desde un endpoint HTTP o desde un handler de otro módulo sin pasar por `Sending`.
- Reintentar errores permanentes o enviar a direcciones suprimidas.
- Construir headers concatenando texto del usuario sin validar CR/LF.
- Guardar credenciales SMTP/AWS en `appsettings` (ver `configuration`).

## Verificación
- Test de integración: dirección suprimida → `Rejected`, el proveedor falso no recibe llamada.
- Test: reenviar el mismo `MessageId` no duplica el envío.
- Test unitario del validador: `Subject` con `\r\n` → 400.
- Los correos de campaña incluyen ambos headers de List-Unsubscribe.
- En dev, el correo llega a Mailpit.
