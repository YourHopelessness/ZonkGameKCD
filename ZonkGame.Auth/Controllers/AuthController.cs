using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using ZonkGame.Auth.Models;
using ZonkGame.Auth.Service.Interfaces;
using ZonkGameCore.ApiUtils;
using ZonkGameCore.ApiUtils.Requests;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ZonkGame.Auth.Controllers
{
    [ApiController]
    [Route("auth")]
    public class AuthController(
        IAuthService authService,
        IPermissionService permissionService) : ControllerBase
    {
        /// <summary>
        /// User authentication by name and password.
        /// Expects an OAuth 2.0 form (application/x-www-form-urlencoded): grant_type=password, username, password
        /// </summary>
        /// <returns>Access token</returns>
        [HttpPost("token")]
        [AllowAnonymous]
        [RawResponse]
        public async Task<IActionResult> Token()
        {
            var request = HttpContext.GetOpenIddictServerRequest()
                ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved");
            var result = await authService.AuthenticateAsync(request);

            return SignIn(result.Principal, result.AuthenticationScheme);
        }

        /// <summary>
        /// Registration of a new user
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost("signup")]
        [AllowAnonymous]
        public async Task<IActionResult> SignUp([FromBody] RegisterRequestModel model)
        {
            await authService.RegisterAsync(model);

            return Created();
        }

        /// <summary>
        /// Check for the availability of access from the user to request a resource
        /// </summary>
        /// <param name="hasAccessRequest">Request parameters</param>
        [HttpGet("hasAccess")]
        [AllowAnonymous]
        public async Task<bool> HasAccess([FromQuery] HasAccessRequest hasAccessRequest)
        {
            await permissionService.HasAccessAsync(hasAccessRequest);

            return true;
        }

        /// <summary>
        /// Leave the account
        /// </summary>
        /// <returns></returns>
        [HttpPost("logout")]
        public async Task Logout()
        {
            var result = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

            var token = result.Properties?.GetTokenValue(JsonWebTokenTypes.AccessToken);
            if (token != null)
            {
                var tokenManager = HttpContext.RequestServices.GetRequiredService<IOpenIddictTokenManager>();
                var tokenEntry = await tokenManager.FindByReferenceIdAsync(token);

                if (tokenEntry != null)
                {
                    await tokenManager.TryRevokeAsync(tokenEntry);
                }
            }
        }

        /// <summary>
        /// Introspect tokens
        /// </summary>
        /// <returns></returns>
        [HttpPost("introspect")]
        public async Task<IActionResult> Introspect()
        {
            var result = await HttpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

            if (!result.Succeeded || result.Principal is null)
                return Unauthorized();

            var principal = result.Principal;

            var response = new
            {
                active = true,
                sub = principal.GetClaim(Claims.Subject),
                name = principal.Identity?.Name,
                scopes = principal.GetScopes(),
                roles = principal.FindAll(Claims.Role).Select(r => r.Value),
                exp = principal.GetClaim(Claims.ExpiresAt),
                aud = principal.GetClaim(Claims.Audience)
            };

            return Ok(response);
        }

    }
}
