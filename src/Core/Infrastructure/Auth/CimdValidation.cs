using System.Text.Json;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

using OpenIddict.Abstractions;
using OpenIddict.Server;

using StackExchange.Redis;

using static OpenIddict.Abstractions.OpenIddictConstants;

using Core.Shared.Security;

namespace Core.Infrastructure.Auth;

internal sealed class CimdValidation(IClientMetadataResolver resolver, IOpenIddictApplicationManager applications,
    OAuthOrigin origin, IHttpContextAccessor accessor, IConnectionMultiplexer redis, IConfiguration config)
    : IOpenIddictServerHandler<OpenIddictServerEvents.ValidateAuthorizationRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.ValidateAuthorizationRequestContext context)
    {
        var request = context.Request;
        var http = accessor.HttpContext!;
        if (!HttpMethods.IsGet(http.Request.Method) || !CimdResolver.IsClientUrl(request.ClientId) ||
            request.CodeChallengeMethod != "S256" || !request.GetResources().SequenceEqual([origin.Resource]) ||
            !request.GetScopes().Any(s => IntegrationScopes.All.Contains(s)))
        {
            context.Reject(Errors.InvalidRequest);
            return;
        }

        ClientMetadata metadata;
        try
        {
            if (!await IntegrationLimits.AllowAsync(redis, http, "cimd:" + http.Connection.RemoteIpAddress,
                    config.GetValue("RateLimiting:Cimd:PermitLimit", 10), 60))
            {
                context.HandleRequest();
                return;
            }

            metadata = await resolver.ResolveAsync(request.ClientId!, context.CancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or JsonException or InvalidOperationException
            or TaskCanceledException or UriFormatException)
        {
            IntegrationMetrics.InvalidClients.Add(1);
            context.Reject(Errors.InvalidClient, "No se pudo validar el documento del cliente.");
            return;
        }

        if (metadata.Id != request.ClientId || !metadata.Redirects.Contains(request.RedirectUri, StringComparer.Ordinal) ||
            (request.HasScope(Scopes.OfflineAccess) && !metadata.Refresh))
        {
            context.Reject(Errors.InvalidRequest);
            return;
        }

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = metadata.Id,
            DisplayName = metadata.Name,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Prefixes.Resource + origin.Resource,
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.Revocation,
                Permissions.ResponseTypes.Code, Permissions.GrantTypes.AuthorizationCode,
                Permissions.Prefixes.Scope + IntegrationScopes.Read, Permissions.Prefixes.Scope + IntegrationScopes.Write,
                Permissions.Prefixes.Scope + IntegrationScopes.Send,
            },
        };
        if (metadata.Refresh)
        {
            descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
        }

        foreach (string redirect in metadata.Redirects)
        {
            descriptor.RedirectUris.Add(new Uri(redirect));
        }

        var ct = context.CancellationToken;
        var client = await applications.FindByClientIdAsync(metadata.Id, ct);
        if (client is null)
        {
            await applications.CreateAsync(descriptor, ct);
        }
        else if (!await applications.ValidateRedirectUriAsync(client, request.RedirectUri!, ct) ||
            await applications.GetDisplayNameAsync(client, ct) != metadata.Name ||
            await applications.HasPermissionAsync(client, Permissions.GrantTypes.RefreshToken, ct) != metadata.Refresh)
        {
            await applications.UpdateAsync(client, descriptor, ct);
        }

        http.Items[typeof(ClientMetadata)] = metadata;
    }
}