using InventoMIS.Data;
using InventoMIS.Data.Identity;
using InventoMIS.Web.Components;
using InventoMIS.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddMudServices();

builder.Services.AddInventoMisData(builder.Configuration, builder.Environment.ContentRootPath);
builder.Services.AddInventoMisIdentityCore().AddSignInManager();

// Shared key ring + application name so the API can validate the cookie this app issues.
var keysDirectory = Path.GetFullPath(Path.Combine(
    builder.Environment.ContentRootPath,
    builder.Configuration["DataProtection:KeysDirectory"] ?? "../data/keys"));
Directory.CreateDirectory(keysDirectory);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory))
    .SetApplicationName("InventoMIS");

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".InventoMIS.Auth";
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/access-denied";
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(12);
});
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CookieForwardingHandler>();
builder.Services.AddHttpClient<InventoApiClient>(client =>
    {
        client.BaseAddress = new Uri(builder.Configuration["Api:BaseUrl"]
            ?? "http://localhost:5109/");
    })
    .AddHttpMessageHandler<CookieForwardingHandler>();

var app = builder.Build();

await app.Services.InitializeInventoMisDatabaseAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// SignInManager needs a real HTTP request/response (cookies), so login/logout are classic
// endpoints posted to from statically rendered pages — not circuit code.
app.MapPost("/account/login", async (
    HttpContext http,
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager) =>
{
    var form = await http.Request.ReadFormAsync();
    var userName = form["username"].ToString();
    var password = form["password"].ToString();
    var returnUrl = form["returnUrl"].ToString();
    if (string.IsNullOrEmpty(returnUrl) || !returnUrl.StartsWith('/'))
        returnUrl = "/";

    var user = await userManager.FindByNameAsync(userName);
    if (user is { IsActive: true })
    {
        var result = await signInManager.PasswordSignInAsync(
            user, password, isPersistent: form["remember"] == "on", lockoutOnFailure: true);
        if (result.Succeeded)
            return Results.LocalRedirect(returnUrl);
        if (result.IsLockedOut)
            return Results.LocalRedirect("/login?error=locked");
    }

    return Results.LocalRedirect($"/login?error=invalid&returnUrl={Uri.EscapeDataString(returnUrl)}");
});

app.MapPost("/account/logout", async (SignInManager<AppUser> signInManager) =>
{
    await signInManager.SignOutAsync();
    return Results.LocalRedirect("/login");
});

// Distinct from the Razor page route /account/change-password — a shared path would be an
// ambiguous match (component pages also accept POST for enhanced forms).
app.MapPost("/account/change-password-submit", async (
    HttpContext http,
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager) =>
{
    var form = await http.Request.ReadFormAsync();
    var current = form["current"].ToString();
    var newPassword = form["new"].ToString();
    var confirm = form["confirm"].ToString();

    var user = await userManager.GetUserAsync(http.User);
    if (user is null)
        return Results.LocalRedirect("/login");
    var forced = user.MustChangePassword ? "&forced=1" : "";
    if (newPassword != confirm)
        return Results.LocalRedirect($"/account/change-password?error=mismatch{forced}");

    var result = await userManager.ChangePasswordAsync(user, current, newPassword);
    if (!result.Succeeded)
        return Results.LocalRedirect($"/account/change-password?error=invalid{forced}");

    user.MustChangePassword = false;
    await userManager.UpdateAsync(user);
    await signInManager.RefreshSignInAsync(user);
    return Results.LocalRedirect("/");
}).RequireAuthorization();

app.Run();
