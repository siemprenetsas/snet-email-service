namespace Core.Infrastructure.Email;

// Único punto de envío de correos (ver skill `email-sending`). F1: SMTP (Mailpit); F4 agrega SES.
public interface IEmailSender
{
    Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken cancellationToken);
}

public sealed record OutgoingEmail(string To, string Subject, string Html, string Text, string? ToName = null);

public sealed record SendResult(string? ProviderMessageId);
