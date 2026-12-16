using Core.Infrastructure.Http;
using Core.Shared.Http;
using Microsoft.AspNetCore.Authentication;
using Core.Infrastructure.Persistence;
using Core.Modules.Identity.Sessions;
using Core.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Core.Modules.Identity;

// Identidad y sesiones (ver skills `authentication` y `authorization`): ASP.NET Core Identity con cookie para la
// SPA, membresías por tenant, invitaciones, setup inicial y suplantación.
internal sealed class IdentityModule(bool api = false) : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppUrlOptions>()
            .BindConfiguration(AppUrlOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        AddIdentity(services);
        if (api)
        {
            services.AddScoped<AuthorizationConsent.Handler>();
            services.AddScoped<ListAuthorizedConnections.Handler>();
            services.AddScoped<RevokeAuthorizedConnection.Handler>();
        }
        services.AddScoped<CreateApiKey.Handler>();
        services.AddScoped<ListApiKeys.Handler>();
        services.AddScoped<RevokeApiKey.Handler>();
        services.AddScoped<GetIntegrationIdentity.Handler>();

        services.AddScoped<PlatformQueries>();
        services.AddScoped<Contracts.IIdentityApi, IdentityApi>();
        services.AddScoped<SessionSelection>();
        services.AddScoped<SessionClaims>();
        services.AddScoped<SessionSignIn>();
        services.AddScoped<SessionReader>();
        services.AddScoped<IDatabaseInitializer, SetupCodeInitializer>();

        services.AddScoped<GetSession.Handler>();
        services.AddScoped<Login.Handler>();
        services.AddScoped<Logout.Handler>();
        services.AddScoped<SwitchTenant.Handler>();
        services.AddScoped<CompleteSetup.Handler>();
        services.AddScoped<ChangePassword.Handler>();
        services.AddScoped<ForgotPassword.Handler>();
        services.AddScoped<ResetPassword.Handler>();
        services.AddScoped<ListMembers.Handler>();
        services.AddScoped<ChangeMemberRole.Handler>();
        services.AddScoped<RemoveMember.Handler>();
        services.AddScoped<InviteMember.Handler>();
        services.AddScoped<ListInvitations.Handler>();
        services.AddScoped<RevokeInvitation.Handler>();
        services.AddScoped<LookupInvitation.Handler>();
        services.AddScoped<AcceptInvitation.Handler>();
        services.AddScoped<StartImpersonation.Handler>();
        services.AddScoped<EndImpersonation.Handler>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/v1/identity").WithTags("Identity");
        GetSession.Map(group);
        OAuthEndpoints.Map(app);
        AuthorizationConsent.Map(group);
        ListAuthorizedConnections.Map(group);
        RevokeAuthorizedConnection.Map(group);
        CreateApiKey.Map(group);
        ListApiKeys.Map(group);
        RevokeApiKey.Map(group);
        GetIntegrationIdentity.Map(group);
        Login.Map(group);
        Logout.Map(group);
        SwitchTenant.Map(group);
        CompleteSetup.Map(group);
        ChangePassword.Map(group);
        ForgotPassword.Map(group);
        ResetPassword.Map(group);
        ListMembers.Map(group);
        ChangeMemberRole.Map(group);
        RemoveMember.Map(group);
        InviteMember.Map(group);
        ListInvitations.Map(group);
        RevokeInvitation.Map(group);
        LookupInvitation.Map(group);
        AcceptInvitation.Map(group);
        StartImpersonation.Map(group);
        EndImpersonation.Map(group);
    }

    private static void AddIdentity(IServiceCollection services)
    {
        services.AddIdentityCore<User>(options =>
            {
                // Longitud antes que reglas de composición (NIST 800-63B).
                options.Password.RequiredLength = IdentityValidation.PasswordMinLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = true;
            })
            .AddSignInManager()
            .AddDefaultTokenProviders()
            .AddErrorDescriber<SpanishIdentityErrorDescriber>()
            .AddClaimsPrincipalFactory<SessionClaimsPrincipalFactory>();

        // Store explícito: AppDbContext no hereda de IdentityDbContext. Sin guardado automático: cada caso de uso
        // guarda una sola vez, junto con la auditoría y el outbox.
        services.AddScoped<IUserStore<User>>(sp => new UserOnlyStore<User, AppDbContext, Guid>(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetService<IdentityErrorDescriber>())
        {
            AutoSaveChanges = false,
        });

        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(2));

        var authentication = services.AddAuthentication("Platform");
        authentication.AddIdentityCookies();
        services.AddScoped<OAuthAccess>();
        authentication.AddScheme<AuthenticationSchemeOptions, OAuthAuthentication>(OAuthAuthentication.SchemeName, null);
        authentication.AddScheme<AuthenticationSchemeOptions, ApiKeyAuthentication>(ApiKeyAuthentication.SchemeName, null);
        authentication.AddPolicyScheme("Platform", null, options =>
            options.ForwardDefaultSelector = context =>
            {
                if (context.Request.Path.StartsWithSegments("/mcp") &&
                    !context.Request.Headers.Authorization.ToString().StartsWith("Bearer sk_", StringComparison.OrdinalIgnoreCase))
                {
                    return OAuthAuthentication.SchemeName;
                }

                // Endpoints públicos: API key si llega una credencial Bearer; si no, la cookie de la SPA.
                if (PublicIntegration.IsIntegrationRequest(context) || context.Request.Path.StartsWithSegments("/mcp"))
                {
                    return ApiKeyAuthentication.SchemeName;
                }

                return IdentityConstants.ApplicationScheme;
            });
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "email_session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;

            // Siempre Secure: detrás del proxy TLS la Api ve HTTP si no confía en X-Forwarded-Proto, y la cookie
            // saldría sin Secure. Los navegadores aceptan cookies Secure en http://localhost (aspire run y compose local).
            options.Cookie.SecurePolicy = Microsoft.AspNetCore.Http.CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            // La API responde 401/403 (ProblemDetails) en vez de redirigir a una página de login.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
            options.Events.OnValidatePrincipal = SessionValidation.ValidatePrincipalAsync;
        });
        services.AddSingleton<IConfigureOptions<SecurityStampValidatorOptions>, ConfigureSessionRefresh>();
    }
}