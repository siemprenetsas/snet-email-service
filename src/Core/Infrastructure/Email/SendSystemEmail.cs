namespace Core.Infrastructure.Email;

// Correo del sistema (invitación, restablecimiento de contraseña). La Api lo publica por el outbox y el Worker
// lo envía. Lleva enlaces con tokens de un solo uso: no se registra en logs.
public sealed record SendSystemEmail(string To, string Subject, string Html, string Text, string? ToName = null);

// Worker: envía el correo. Los errores de red del SMTP se reintentan con la política de errores transitorios.
public static class SendSystemEmailHandler
{
    public static Task Handle(SendSystemEmail message, IEmailSender sender, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sender);

        return sender.SendAsync(
            new OutgoingEmail(message.To, message.Subject, message.Html, message.Text, message.ToName),
            cancellationToken);
    }
}
