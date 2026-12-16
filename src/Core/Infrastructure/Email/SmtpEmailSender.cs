using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Core.Infrastructure.Email;

// Envío por SMTP con MailKit. En desarrollo y en el despliegue local apunta a Mailpit (sin TLS ni credenciales).
internal sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        EmailOptions settings = options.Value;

        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(
            HeaderSanitizer.Ensure(settings.FromName, nameof(settings.FromName)),
            HeaderSanitizer.Ensure(settings.FromAddress, nameof(settings.FromAddress))));
        message.To.Add(new MailboxAddress(
            HeaderSanitizer.Ensure(email.ToName ?? string.Empty, nameof(email.ToName)),
            HeaderSanitizer.Ensure(email.To, nameof(email.To))));
        message.Subject = HeaderSanitizer.Ensure(email.Subject, nameof(email.Subject));
        message.Body = new BodyBuilder { HtmlBody = email.Html, TextBody = email.Text }.ToMessageBody();

        string host = settings.SmtpHost
            ?? throw new InvalidOperationException("Falta el servidor SMTP (Email:SmtpHost o la cadena 'mailpit').");

        using var client = new SmtpClient();
        await client.ConnectAsync(host, settings.SmtpPort, SecureSocketOptions.None, cancellationToken);
        MailKit.SendResult result = await client.SendAsync(new SmtpSendRequest(message), cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);

        return new SendResult(result.ResponseText);
    }
}
