using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using PartnerOs.Access;
using PartnerOs.Audit;
using PartnerOs.Scheduling;
using PartnerOs.Triage;

namespace PartnerOs.Host.Api;

/// <summary>
/// The HTTP surface of ADR-0019 §2: a session cookie (HttpOnly, SameSite=Strict), an antiforgery header on every
/// unsafe call, a rate limit on sign-in, strict security headers, and the built web app from <c>wwwroot</c>.
/// </summary>
internal static class ApiSetup
{
    public const string AntiforgeryHeader = "X-CSRF-TOKEN";

    public static IServiceCollection AddPartnerOsApi(this IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "partneros.session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // plain http on 127.0.0.1 only
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.Events.OnValidatePrincipal = AccessModule.ValidateSessionAsync;
            options.Events.OnRedirectToLogin = context => Status(context.Response, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => Status(context.Response, StatusCodes.Status403Forbidden);
        });
        services.AddAuthorization();
        services.AddAntiforgery(options =>
        {
            options.HeaderName = AntiforgeryHeader;
            options.Cookie.Name = "partneros.csrf";
            options.Cookie.SameSite = SameSiteMode.Strict;
        });
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter(AccessModule.SignInRateLimit, window =>
            {
                window.PermitLimit = 5;
                window.Window = TimeSpan.FromMinutes(1);
                window.QueueLimit = 0;
            });
        });
        services.AddProblemDetails();
        return services;
    }

    public static WebApplication UsePartnerOsApi(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.Use(SecurityHeaders.AddAsync);
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        var api = app.MapGroup("/api/v1").RequireAuthorization().AddEndpointFilter(ValidateAntiforgeryAsync);
        api.MapAccessEndpoints();
        api.MapTriageEndpoints();
        api.MapSchedulingEndpoints();
        api.MapAuditEndpoints();
        app.MapFallback("/api/{**rest}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "No such API endpoint."));
        app.MapFallbackToFile("index.html");
        return app;
    }

    /// <summary>GET, HEAD and OPTIONS change nothing; every other call needs the antiforgery header.</summary>
    private static async ValueTask<object?> ValidateAntiforgeryAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var method = http.Request.Method;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method)
            && !await http.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(http).ConfigureAwait(false))
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Missing or invalid antiforgery token.");
        }

        return await next(context).ConfigureAwait(false);
    }

    private static Task Status(HttpResponse response, int status)
    {
        response.StatusCode = status;
        return Task.CompletedTask;
    }
}
