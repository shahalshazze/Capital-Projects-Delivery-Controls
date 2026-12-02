using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace CapitalProjects.Web.Security;

public static class AuthenticationConfiguration
{
    public static IServiceCollection AddPlatformAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var validationMode = configuration.GetValue<bool>(
            "Authentication:Validation:Enabled");

        if (validationMode &&
            !environment.IsEnvironment("Validation"))
        {
            throw new InvalidOperationException(
                "Validation authentication is restricted to the Validation environment.");
        }

        services.AddAuthentication(
            JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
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

                if (validationMode)
                {
                    var issuer = configuration[
                        "Authentication:Validation:Issuer"];

                    var audience = configuration[
                        "Authentication:Validation:Audience"];

                    var signingKey = configuration[
                        "Authentication:Validation:SigningKey"];

                    if (string.IsNullOrWhiteSpace(issuer) ||
                        string.IsNullOrWhiteSpace(audience) ||
                        string.IsNullOrWhiteSpace(signingKey))
                    {
                        throw new InvalidOperationException(
                            "Validation authentication configuration is incomplete.");
                    }

                    var keyBytes =
                        Convert.FromBase64String(signingKey);

                    if (keyBytes.Length < 32)
                    {
                        throw new InvalidOperationException(
                            "Validation signing key must contain at least 32 bytes.");
                    }

                    options.Audience = audience;

                    options.TokenValidationParameters.ValidIssuer =
                        issuer;

                    options.TokenValidationParameters.ValidAudience =
                        audience;

                    options.TokenValidationParameters.IssuerSigningKey =
                        new SymmetricSecurityKey(keyBytes);

                    options.TokenValidationParameters.ValidAlgorithms =
                        new[] { SecurityAlgorithms.HmacSha256 };

                    options.TokenValidationParameters.ClockSkew =
                        TimeSpan.Zero;
                }
                else
                {
                    options.Authority =
                        configuration["Authentication:Authority"];

                    options.Audience =
                        configuration["Authentication:Audience"];
                }
            });

        services.AddAuthorization();

        services.AddScoped<PermissionEvaluator>();
        services.AddScoped<ScopedAuthorizationService>();
        services.AddScoped<AuthorizationGate>();
        services.AddScoped<GrantDelegationPolicy>();

        services.AddScoped<
            IAuthorizationHandler,
            ScopedPermissionHandler>();

        return services;
    }
}