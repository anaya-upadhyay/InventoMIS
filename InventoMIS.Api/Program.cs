using FluentValidation;
using InventoMIS.Api.Endpoints;
using InventoMIS.Api.Infrastructure;
using InventoMIS.Data;
using InventoMIS.Data.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInventoMisData(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddInventoMisIdentityCore();

// The Web app issues the Identity application cookie; the API validates the very same cookie.
// That requires both hosts to share a Data Protection key ring and application name.
var keysDirectory = Path.GetFullPath(Path.Combine(
    builder.Environment.ContentRootPath,
    builder.Configuration["DataProtection:KeysDirectory"] ?? "../data/keys"));
Directory.CreateDirectory(keysDirectory);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory))
    .SetApplicationName("InventoMIS");

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, options =>
    {
        options.Cookie.Name = ".InventoMIS.Auth";
        // An API returns status codes, never login redirects.
        options.Events = new CookieAuthenticationEvents
        {
            OnRedirectToLogin = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            },
            OnRedirectToAccessDenied = ctx =>
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            },
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", p => p.RequireRole(AppRoles.Admin));
    // Every endpoint requires an authenticated user unless explicitly opened up.
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

builder.Services.AddOpenApi();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddExceptionHandler<DomainRuleExceptionHandler>();
builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();

await app.Services.InitializeInventoMisDatabaseAsync();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// Proves cookie auth end-to-end from the Web host; real module endpoints arrive in Phase 2.
app.MapGet("/api/me", (HttpContext http) => Results.Ok(new
{
    userName = http.User.Identity?.Name,
    roles = http.User.Claims
        .Where(c => c.Type == System.Security.Claims.ClaimTypes.Role)
        .Select(c => c.Value)
        .ToArray(),
}));

app.MapLookupEndpoints();
app.MapPartyEndpoints();
app.MapItemEndpoints();
app.MapAdminEndpoints();
app.MapTradingEndpoints();
app.MapReportEndpoints();
app.MapAccountingEndpoints();

app.Run();
