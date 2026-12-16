using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Core.Infrastructure.Auth;

// Solo el compose local necesita TLS dentro del contenedor. En producción termina TLS el proxy de confianza.
internal static class LocalHttps
{
    public static bool IsLocalCompose(this IHostApplicationBuilder builder) =>
        builder.Configuration.GetValue<bool>("OAuth:LocalCompose") &&
        builder.Configuration["OAuth:Issuer"] == "https://localhost:8443" &&
        Uri.TryCreate(builder.Configuration["App:PublicBaseUrl"], UriKind.Absolute, out var url) && url.IsLoopback;

    public static void ConfigureIntegrationHost(this WebApplicationBuilder builder)
    {
        if (BuildTimeDocument.IsGenerating)
        {
            return;
        }

        if (builder.Environment.IsDevelopment())
        {
            string dist = Path.GetFullPath("../Web/dist", builder.Environment.ContentRootPath);
            if (Directory.Exists(dist))
            {
                builder.Environment.WebRootFileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(dist);
            }
        }

        if (!builder.IsLocalCompose())
        {
            return;
        }

        builder.WebHost.ConfigureKestrel(server =>
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName("localhost");
            request.CertificateExtensions.Add(names.Build());
            var now = TimeProvider.System.GetUtcNow();
            var certificate = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(30));
            server.ListenAnyIP(builder.Configuration.GetValue("HTTP_PORTS", 8080));
            server.ListenAnyIP(8443, endpoint => endpoint.UseHttps(certificate));
        });
    }
}