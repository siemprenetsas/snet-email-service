using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Core.Infrastructure.Email;

namespace IntegrationTests.Infrastructure;

// Captura los correos en vez de enviarlos. Los tests esperan a que llegue el correo de un destinatario.
public sealed partial class FakeEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<OutgoingEmail> _sent = new();

    public IReadOnlyCollection<OutgoingEmail> Sent => _sent;

    public Task<SendResult> SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        _sent.Enqueue(email);
        return Task.FromResult(new SendResult("fake"));
    }

    public void Clear() => _sent.Clear();

    public async Task<OutgoingEmail> WaitForAsync(string to, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            OutgoingEmail? email = _sent.LastOrDefault(e => string.Equals(e.To, to, StringComparison.OrdinalIgnoreCase));
            if (email is not null)
            {
                return email;
            }

            await Task.Delay(100, timeout.Token);
        }
    }

    // Valor de un parámetro del fragmento del primer enlace del correo (#token=...&user=...).
    public static string FragmentValue(OutgoingEmail email, string name)
    {
        ArgumentNullException.ThrowIfNull(email);
        Match match = Regex.Match(email.Text, $@"[#&]{Regex.Escape(name)}=([^&\s]+)");
        match.Success.ShouldBeTrue($"el correo no trae '{name}' en el enlace");
        return Uri.UnescapeDataString(match.Groups[1].Value);
    }
}
