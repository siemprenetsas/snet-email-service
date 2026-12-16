using System.Data.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Core.Infrastructure.Email;

public static class EmailExtensions
{
    // Nombre del recurso SMTP en el AppHost (builder.AddMailPit("mailpit")).
    public const string SmtpConnectionName = "mailpit";

    public static IHostApplicationBuilder AddEmail(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddOptions<EmailOptions>()
            .BindConfiguration(EmailOptions.SectionName)
            .PostConfigure(options => ApplyConnectionString(options, builder.Configuration))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
        return builder;
    }

    // "Endpoint=smtp://host:puerto" → host y puerto.
    private static void ApplyConnectionString(EmailOptions options, IConfiguration configuration)
    {
        string? connectionString = configuration.GetConnectionString(SmtpConnectionName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var parts = new DbConnectionStringBuilder { ConnectionString = connectionString };
        if (parts.TryGetValue("Endpoint", out object? endpoint)
            && Uri.TryCreate(endpoint?.ToString(), UriKind.Absolute, out Uri? uri))
        {
            options.SmtpHost = uri.Host;
            options.SmtpPort = uri.Port;
        }
    }
}
