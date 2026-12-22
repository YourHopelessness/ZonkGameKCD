using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using System.Reflection;
using ZonkGame.Auth.Models;
using ZonkGame.Auth.Service.Interfaces;
using ZonkGame.Auth.Service.Services;
using ZonkGame.DB.Context;
using ZonkGame.DB.Entites.Auth;
using ZonkGame.DB.Enum;
using ZonkGame.DB.Repositories.Interfaces;
using ZonkGame.DB.Repositories.Services;
using ZonkGameCore.ApiConfiguration;
using ZonkGameCore.ApiUtils;
using ZonkGameCore.ApiUtils.ApiClients;
using ZonkGameCore.ApiUtils.Authorization;
using ZonkGameCore.Utils.Resource;

internal class Program
{
    private static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Add resource updater 
        ResourceUpdater.RegisterResorceUpdater(
            builder.Services,
            builder.Configuration
                   .GetSection(AuthConfiguration.Position)
                   .GetConnectionString(AuthConfiguration.ConnectionString)
            ?? throw new ArgumentNullException(AuthConfiguration.Position + AuthConfiguration.ConnectionString));

        // Add external api config
        builder.Services.Configure<ExternalApiConfiguration>(
            builder.Configuration.GetSection(ExternalApiConfiguration.Position));

        // Register auth
        builder.Services.AddControllers(opt => opt.Filters.Add<ZonkAuthorizeFilter>());
        builder.Services.AddHttpClient();
        builder.Services.AddScoped<IAuthApiClient, AuthApiClient>();
        ZonkAuthorizeFilter.ApiEnumRoute = ApiEnumRoute.AuthApi;

        builder.Services.AddOpenApi();
        builder.Services.AddEndpointsApiExplorer();
        var publicAddress = builder.Configuration.GetPublicAuthAddress();
        builder.Services.AddZonkSwagger("Zonk authorization", publicAddress, publicAddress);
        builder.Services.AddCors();

        // Add repositories
        builder.Services.AddScoped<IRoleRepository, RoleRepository>();

        // Register services
        builder.Services.AddScoped<IPermissionService, PermissionService>();
        builder.Services.AddScoped<IAuthService, AuthService>();
        builder.Services.AddScoped<IAdminService, AdminService>();
        builder.Services
               .AddIdentity<ApplicationUser, IdentityRole>()
               .AddEntityFrameworkStores<AuthContext>()
               .AddDefaultTokenProviders();

        // Identity checks cookies by default, but users come with a token
        builder.Services.Configure<AuthenticationOptions>(options =>
        {
            options.DefaultAuthenticateScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
            options.DefaultChallengeScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
        });

        // Register OpenIdDict for the authorization
        builder.Services.AddOpenIddict()
            .AddCore(options =>
            {
                options.UseEntityFrameworkCore()
                       .UseDbContext<AuthContext>();
            })
            .AddServer(options =>
            {
                options.AllowPasswordFlow();

                options.AcceptAnonymousClients();

                options.SetAuthorizationEndpointUris("/auth/authorize")
                       .SetTokenEndpointUris("/auth/token")
                       .SetIntrospectionEndpointUris("/auth/introspect");
                options.AddDevelopmentEncryptionCertificate()
                       .AddDevelopmentSigningCertificate();

                var authConfiguration = builder.Configuration.GetSection(AuthConfiguration.Position);
                var aspNetCore = options.UseAspNetCore()
                       .EnableTokenEndpointPassthrough();

                // Inside docker the services talk over http
                if (authConfiguration.GetValue<bool>("AllowHttp"))
                    aspNetCore.DisableTransportSecurityRequirement();

                // Needed when users and other services open this one by different addresses
                if (authConfiguration.GetValue<string>("Issuer") is { Length: > 0 } issuer)
                    options.SetIssuer(new Uri(issuer));

                options.UseReferenceAccessTokens();

                // Add encrypt for agents
                options.AddEncryptionKey(new SymmetricSecurityKey(
                    Convert.FromBase64String(
                        builder.Configuration
                               .GetSection(AuthConfiguration.Position)
                               .GetSection("AgentToken").Value
                        ?? throw new ArgumentNullException("AgentToken"))));
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.UseAspNetCore();
            });

        var app = builder.Build();
        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
            // The Swagger page is opened from the game API
            app.UseCors(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
            app.UseSwagger();
        }
        
        app.UseHttpsRedirection();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.UseMiddleware<ApiResponseMiddleware>();

        // Update resources
        await ResourceUpdater.UpdateResources(
            Assembly.GetExecutingAssembly(),
            app.Services,
            ZonkGame.DB.Enum.ApiEnumRoute.AuthApi);

        await RegisterGameApi(
            app.Services,
            builder.Configuration
                   .GetSection(AuthConfiguration.Position)
                   .GetValue<string>("AuthSecret")
            ?? throw new ArgumentNullException("AuthSecret"));

        app.Run();
    }

    /// <summary>
    /// Allows the game API to check the tokens of its users
    /// </summary>
    private static async Task RegisterGameApi(IServiceProvider services, string secret)
    {
        using var scope = services.CreateScope();
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var clientId = ApiEnumRoute.ZonkBaseGameApi.ToString();

        if (await applications.FindByClientIdAsync(clientId) is not null)
            return;

        await applications.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientSecret = secret,
            ClientType = OpenIddictConstants.ClientTypes.Confidential,
            DisplayName = "Zonk game API",
            Permissions = { OpenIddictConstants.Permissions.Endpoints.Introspection }
        });
    }
}
