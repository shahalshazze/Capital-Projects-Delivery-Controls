using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace CapitalProjects.Web.Security;

public static class AuthenticationConfiguration
{
    public static IServiceCollection AddPlatformAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddAuthentication(
            JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority =
                    configuration["Authentication:Authority"];

                options.Audience =
                    configuration["Authentication:Audience"];

                options.RequireHttpsMetadata = true;
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.SaveToken = false;

                options.TokenValidationParameters =
                    new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        RequireSignedTokens = true,
                        RequireExpirationTime = true,
                        ClockSkew = TimeSpan.FromMinutes(1),
                        NameClaimType = "sub"
                    };
            });
services.AddAuthorization();

services.AddScoped<PermissionEvaluator>();
services.AddScoped<ScopedAuthorizationService>();
services.AddScoped<AuthorizationGate>();
        services.AddScoped<GrantDelegationPolicy>();
services.AddScoped<
    Microsoft.AspNetCore.Authorization.IAuthorizationHandler,
    ScopedPermissionHandler>();
        return services;
    }
}