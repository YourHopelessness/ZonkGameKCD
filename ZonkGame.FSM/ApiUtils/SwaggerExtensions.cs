using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using ZonkGameCore.ApiConfiguration;

namespace ZonkGameCore.ApiUtils
{
    /// <summary>
    /// Swagger settings shared by the API projects
    /// </summary>
    public static class SwaggerExtensions
    {
        private const string SecuritySchemeName = "Password";

        /// <summary>
        /// Adds a Swagger document with a login form. The received token is sent with every request
        /// </summary>
        /// <param name="services">Service collection</param>
        /// <param name="title">Title of the document</param>
        /// <param name="authAddress">Address of the authorization service that a browser can open</param>
        /// <param name="serverAddress">Address for the requests, if the document is opened from another service</param>
        public static IServiceCollection AddZonkSwagger(
            this IServiceCollection services,
            string title,
            string authAddress,
            string? serverAddress = null)
        {
            return services.AddSwaggerGen(options =>
            {
                options.SwaggerDoc("v1", new OpenApiInfo { Title = title, Version = "v1" });
                if (serverAddress is not null)
                    options.AddServer(new OpenApiServer { Url = serverAddress });

                options.AddSecurityDefinition(SecuritySchemeName, new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.OAuth2,
                    Flows = new OpenApiOAuthFlows
                    {
                        Password = new OpenApiOAuthFlow
                        {
                            TokenUrl = new Uri($"{authAddress}/auth/token"),
                            Scopes = new Dictionary<string, string>()
                        }
                    }
                });
                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(SecuritySchemeName, document)] = []
                });
            });
        }

        /// <summary>
        /// Address of the authorization service that a browser can open
        /// </summary>
        public static string GetPublicAuthAddress(this IConfiguration configuration)
        {
            var authApi = configuration
                .GetSection(ExternalApiConfiguration.Position)
                .GetSection(nameof(ExternalApiConfiguration.AuthApi))
                .Get<AuthApiConfiguration>();
            var address = authApi?.AuthApiPublicAddress ?? authApi?.AuthApiAddress
                ?? throw new InvalidOperationException("Authorization api address not found");

            return address.TrimEnd('/');
        }
    }
}
