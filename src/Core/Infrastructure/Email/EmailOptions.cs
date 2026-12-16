using System.ComponentModel.DataAnnotations;

namespace Core.Infrastructure.Email;

// Configuración del envío (sección `Email`). El servidor SMTP sale de la cadena de conexión `mailpit` que
// inyecta Aspire ("Endpoint=smtp://host:puerto") o de Email:Smtp:Host/Port.
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    [Required]
    [EmailAddress]
    public string FromAddress { get; set; } = "no-reply@email-platform.local";

    [Required]
    public string FromName { get; set; } = "Plataforma de email";

    public string? SmtpHost { get; set; }

    [Range(1, 65535)]
    public int SmtpPort { get; set; } = 1025;
}
