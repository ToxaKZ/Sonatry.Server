using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sonatry.Server;
using Sonatry.Application;

namespace Sonatry.Web.Server;

public sealed class WebUiPlugin : IServerInterfacePlugin
{
    public const string Scheme = "SonatryWeb";
    public string Id => "web";

    public void Register(IServiceCollection services, ServerOptions options)
    {
        var directory = Path.Combine(Path.GetDirectoryName(options.ConfigurationPath)!, "web-keys");
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        services.AddDataProtection().PersistKeysToFileSystem(new(directory)).SetApplicationName("Sonatry.Web");
        services.AddSingleton<WebSessionStore>();
        var suffix = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(options.ConfigurationPath)))[..12];
        services.AddAuthentication(Scheme).AddCookie(Scheme, cookie =>
        {
            cookie.Cookie.Name = "Sonatry.Web." + suffix;
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SameSite = SameSiteMode.Strict;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            cookie.LoginPath = "/web/login";
            cookie.AccessDeniedPath = "/web/login";
            cookie.ExpireTimeSpan = TimeSpan.FromHours(8);
            cookie.SlidingExpiration = false;
            cookie.Events.OnValidatePrincipal = context =>
            {
                var sessions = context.HttpContext.RequestServices.GetRequiredService<WebSessionStore>();
                try { _ = WebAccess.Identity(context.Principal!, sessions); }
                catch (ServerException) { context.RejectPrincipal(); }
                return Task.CompletedTask;
            };
            cookie.Events.OnRedirectToLogin = context =>
            {
                if (context.Request.Path.StartsWithSegments("/web/downloads") || context.Request.Path.StartsWithSegments("/web/imports"))
                    context.Response.StatusCode = 401;
                else context.Response.Redirect("/web/login");
                return Task.CompletedTask;
            };
        });
        services.AddAuthorization(authorization => authorization.AddPolicy(Scheme,
            policy => policy.AddAuthenticationSchemes(Scheme).RequireAuthenticatedUser()));
        services.AddAntiforgery();
        services.Configure<FormOptions>(form =>
        {
            form.MultipartBodyLengthLimit = ManagedImports.MaximumBytes;
            form.ValueLengthLimit = 32768;
        });
        services.AddCascadingAuthenticationState();
        services.AddRazorComponents().AddInteractiveServerComponents()
            .AddHubOptions(hub => hub.MaximumReceiveMessageSize = 2L * OperationCatalog.MaximumJsonBytes + 65536);
        services.AddScoped<WebAccess>();
        services.AddScoped<WebConnectionState>();
        services.AddScoped<CircuitHandler>(provider => provider.GetRequiredService<WebConnectionState>());
    }

    public static bool Owns(PathString path) => path == "/" || path.StartsWithSegments("/web") ||
        path.StartsWithSegments("/_blazor") || path.StartsWithSegments("/_framework");

    public static void Use(WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            if (Owns(context.Request.Path))
            {
                if (!RequestSecurity.SafeOrigin(context.Request))
                {
                    context.Response.StatusCode = 403;
                    return;
                }
                context.Response.Headers.CacheControl = "no-store";
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "DENY";
                // Chromium sends Origin: null for form POSTs under no-referrer, which fails the same-origin check.
                context.Response.Headers["Referrer-Policy"] = "same-origin";
            }
            await next();
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
    }

    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/", () => Results.Redirect("/web")).ExcludeFromDescription();
        endpoints.MapGet("/web/login", LoginPage).AllowAnonymous().ExcludeFromDescription();
        endpoints.MapPost("/web/login", LoginAsync).AllowAnonymous().DisableAntiforgery().ExcludeFromDescription();
        endpoints.MapPost("/web/logout", async (HttpContext context, IAntiforgery antiforgery, WebSessionStore sessions) =>
        {
            if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest("Обновите страницу и повторите действие.");
            sessions.Remove(context.User.FindFirstValue("sonatry:session"));
            await context.SignOutAsync(Scheme);
            return Results.Redirect("/web/login");
        }).RequireAuthorization(Scheme).DisableAntiforgery().ExcludeFromDescription();
        endpoints.MapPost("/web/imports", UploadAsync).RequireAuthorization(Scheme).DisableAntiforgery().ExcludeFromDescription();
        endpoints.MapGet("/web/downloads/{id:guid}", (HttpContext context, Guid id, ManagedDownloads downloads, WebSessionStore sessions) =>
        {
            var file = downloads.Get(WebAccess.Identity(context.User, sessions), id);
            return Results.File(file.Path, file.Receipt.ContentType, file.Receipt.FileName, enableRangeProcessing: true);
        }).RequireAuthorization(Scheme).ExcludeFromDescription();
        endpoints.MapRazorComponents<WebApp>().AddInteractiveServerRenderMode().RequireAuthorization(Scheme);
    }

    private static IResult LoginPage(HttpContext context, IAntiforgery antiforgery)
    {
        if (context.User.Identity?.IsAuthenticated == true) return Results.Redirect("/web");
        var token = antiforgery.GetAndStoreTokens(context);
        var encoder = HtmlEncoder.Default;
        var failed = context.Request.Query.ContainsKey("failed") ? "<p class=error>Ключ не подошёл. Проверьте ключ доступа сервера.</p>" : "";
        return Results.Content("<!doctype html><html lang=ru><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'>" +
            "<title>Вход · Sonatry</title><style>" + WebStyle.Css + "</style><main class=login><div class=eyebrow>SONATRY / WEB</div><h1>Войти на сервер</h1>" +
            "<p>Введите ключ доступа Sonatry. Это ключ сервера, а не ключ LLM-провайдера.</p>" + failed +
            "<form method=post action=/web/login><input type=hidden name='" + encoder.Encode(token.FormFieldName) + "' value='" + encoder.Encode(token.RequestToken ?? "") +
            "'><label>Ключ доступа<input name=accessToken type=password autocomplete=off required maxlength=1017 autofocus></label>" +
            "<button class=primary type=submit>Войти</button></form><p class=muted>Ключ хранится рядом с конфигурацией сервера: .credentials/sonatry-host-owner.secret. Для просмотра можно использовать отдельный ключ sonatry-host-read.</p></main></html>", "text/html; charset=utf-8");
    }

    private static async Task<IResult> LoginAsync(HttpContext context, IAntiforgery antiforgery, WebSessionStore sessions)
    {
        if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest("Обновите страницу входа и повторите попытку.");
        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var expires = DateTimeOffset.UtcNow.AddHours(8);
        var session = sessions.Create("Bearer " + form["accessToken"], expires);
        if (session is null) return Results.Redirect("/web/login?failed=1");
        Claim[] claims = [new("sonatry:session", session),
            new("sonatry:expires", expires.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture))];
        await context.SignInAsync(Scheme, new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme)),
            new AuthenticationProperties { IsPersistent = false, ExpiresUtc = expires, AllowRefresh = false });
        return Results.Redirect("/web");
    }

    private static async Task<IResult> UploadAsync(HttpContext context, IAntiforgery antiforgery, ManagedImports imports, WebSessionStore sessions)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = ManagedImports.MaximumBytes + 65536;
        if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest("Обновите страницу и повторите загрузку.");
        WebAccess.Identity(context.User, sessions).Require("control");
        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var file = form.Files.GetFile("audio") ?? throw new ArgumentException("Выберите WAV-файл.");
        await using var input = file.OpenReadStream();
        var receipt = await imports.SaveAsync(input, file.FileName, file.Length, context.RequestAborted);
        return Results.Redirect("/web?import=" + receipt.Id);
    }

    private static async Task<bool> ValidFormAsync(HttpContext context, IAntiforgery antiforgery)
    {
        try { await antiforgery.ValidateRequestAsync(context); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }
}
