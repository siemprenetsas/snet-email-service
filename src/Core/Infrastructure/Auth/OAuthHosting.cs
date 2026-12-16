using System.Security.Cryptography.X509Certificates;

using Core.Infrastructure.Persistence;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using OpenIddict.Abstractions;
using OpenIddict.Server;

using Core.Shared.Security;

namespace Core.Infrastructure.Auth;

internal sealed record OAuthOrigin(string Issuer)
{
    public string Resource => Issuer.TrimEnd('/') + "/mcp";
}

internal static class OAuthHosting
{
    private static readonly string[] SupportedScopes = IntegrationScopes.All;

    public static void AddOAuth(this IHostApplicationBuilder builder)
    {
        var services = builder.Services;
        var issuer = new Uri(builder.Configuration["OAuth:Issuer"] ?? "https://localhost:7450");
        if (issuer.Scheme != "https" || issuer.PathAndQuery != "/" || issuer.Fragment.Length != 0 || issuer.UserInfo.Length != 0)
        {
            throw new InvalidOperationException("OAuth:Issuer debe ser un origen HTTPS.");
        }

        var origin = new OAuthOrigin(issuer.AbsoluteUri);
        services.AddSingleton(origin);
        services.AddScoped<ConsentStore>();
        services.AddScoped<IClientMetadataResolver, CimdResolver>();
        services.AddOpenIddict()
            .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<AppDbContext>())
            .AddServer(options =>
            {
                options.SetIssuer(issuer)
                    .SetConfigurationEndpointUris("/.well-known/oauth-authorization-server")
                    .SetAuthorizationEndpointUris("/connect/authorize")
                    .SetTokenEndpointUris("/connect/token")
                    .SetRevocationEndpointUris("/connect/revocation")
                    .AllowAuthorizationCodeFlow().AllowRefreshTokenFlow()
                    .RequireProofKeyForCodeExchange()
                    .RegisterResources(origin.Resource)
                    .RegisterScopes([.. IntegrationScopes.All, "offline_access"])
                    .SetAccessTokenLifetime(TimeSpan.FromMinutes(15))
                    .SetRefreshTokenLifetime(TimeSpan.FromDays(30))
                    .DisableSlidingRefreshTokenExpiration()
                    .SetRefreshTokenReuseLeeway(TimeSpan.Zero);
                options.Configure(o => o.CodeChallengeMethods.Remove("plain"));
                options.AddEventHandler<OpenIddictServerEvents.ValidateAuthorizationRequestContext>(eventBuilder =>
                    eventBuilder.UseScopedHandler<CimdValidation>()
                        .SetOrder(OpenIddictServerHandlers.Authentication.ValidateAuthentication.Descriptor.Order - 500));
                options.AddEventHandler<OpenIddictServerEvents.HandleConfigurationRequestContext>(eventBuilder =>
                    eventBuilder.UseInlineHandler(context =>
                    {
                        context.Metadata["client_id_metadata_document_supported"] = true;
                        return ValueTask.CompletedTask;
                    }));
                if (builder.Environment.IsDevelopment() || builder.IsLocalCompose() || BuildTimeDocument.IsGenerating)
                {
                    options.AddEphemeralEncryptionKey().AddEphemeralSigningKey();
                }
                else
                {
                    options.AddSigningCertificate(Load(builder.Configuration, "Signing"))
                        .AddEncryptionCertificate(Load(builder.Configuration, "Encryption"));
                }

                options.UseAspNetCore().EnableAuthorizationEndpointPassthrough().EnableTokenEndpointPassthrough();
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.AddAudiences(origin.Resource);
                options.EnableTokenEntryValidation();
                options.EnableAuthorizationEntryValidation();
                options.UseAspNetCore();
            });
    }

    public static void MapResourceMetadata(this WebApplication app) =>
        app.MapGet("/.well-known/oauth-protected-resource/mcp", (OAuthOrigin origin) => TypedResults.Ok(new
        {
            resource = origin.Resource,
            authorization_servers = new[] { origin.Issuer },
            scopes_supported = SupportedScopes,
        })).AllowAnonymous().ExcludeFromDescription();

    private static X509Certificate2 Load(IConfiguration config, string use) =>
        X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(config[$"OAuth:{use}Certificate"] ??
            throw new InvalidOperationException($"Falta OAuth:{use}Certificate.")),
            config[$"OAuth:{use}Password"], X509KeyStorageFlags.EphemeralKeySet);
}