using System.Net;
using System.Security.Claims;
using LoginApp;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;

// DEMO ONLY. Not production code: no rate limiting, no antiforgery tokens, no security stamp in the cookie.
// See README "设计要点" for what a real system needs on top of this.
const string SeedUser = "alice";
var seedPassword = Environment.GetEnvironmentVariable("DEMO_PASSWORD")
    ?? throw new InvalidOperationException("Set DEMO_PASSWORD (run.sh generates a random one).");
var dbPath = Environment.GetEnvironmentVariable("DEMO_DB") ?? "login.db";
var demoMode = Environment.GetEnvironmentVariable("DEMO_MODE") == "1";

var builder = WebApplication.CreateBuilder(args);
var store = new SqliteCredentialStore($"Data Source={dbPath}");
await store.InitializeAsync(SeedUser, seedPassword);

builder.Services.AddSingleton<ICredentialStore>(store);
builder.Services.AddSingleton<HybridPasswordHasher>();
builder.Services.AddSingleton<LoginService>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // TLS ends at nginx. Trust X-Forwarded-* only from the private Docker network the proxies live on.
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.16.0.0/12"));
    o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("192.168.0.0/16"));
});

var app = builder.Build();
app.UseForwardedHeaders();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Content("""
    <!doctype html><meta charset="utf-8"><title>登录</title>
    <form method="post" action="/login" style="font:20px sans-serif;max-width:320px;margin:80px auto;display:grid;gap:12px">
      <h2>登录</h2>
      <input name="userName" placeholder="用户名" value="alice">
      <input name="password" type="password" placeholder="密码">
      <button>登录</button>
    </form>
    """, "text/html; charset=utf-8"));

app.MapPost("/login", async (HttpContext http, LoginService login) =>
{
    var form = await http.Request.ReadFormAsync();
    var (outcome, user) = await login.LoginAsync(form["userName"].ToString(), form["password"].ToString());
    if (outcome != LoginOutcome.SignedIn || user is null)
        return Results.Unauthorized();

    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, user.UserName)], CookieAuthenticationDefaults.AuthenticationScheme);
    await http.SignInAsync(new ClaimsPrincipal(identity));
    return Results.Ok(new { signedIn = user.UserName });
});

app.MapPost("/logout", async (HttpContext http) =>
{
    await http.SignOutAsync();
    return Results.Ok(new { signedOut = true });
});

app.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(new { user = user.Identity!.Name })).RequireAuthorization();

if (demoMode)
{
    // Demo only: shows the algorithm and record version, never the hash or the password.
    app.MapGet("/debug/account/{name}", async (string name, ICredentialStore users) =>
        await users.FindAsync(name) is { } u
            ? Results.Ok(new { user = u.UserName, algorithm = HybridPasswordHasher.Describe(u.PasswordHash), version = u.CredentialVersion })
            : Results.NotFound());
}

app.Run();
