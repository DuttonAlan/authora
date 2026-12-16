// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);
var authora = builder.Configuration.GetSection("Authora");

// This is all an application needs to let users sign in with Authora.
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    .AddCookie()
    .AddOpenIdConnect(options =>
    {
        options.Authority = authora["Authority"];
        options.ClientId = authora["ClientId"];
        options.ClientSecret = authora["ClientSecret"];

        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query; // the default, form_post, is not supported

        options.Scope.Add("email"); // next to openid and profile, which are the default
        options.MapInboundClaims = false;
        options.TokenValidationParameters.NameClaimType = "name";
        options.SaveTokens = true; // signing out sends the ID Token to Authora

        // Only for local evaluation, remove both in your application: this example runs on plain HTTP, where browsers
        // refuse the default cookies, and the local Authora has a self-signed certificate.
        AllowCookiesOverHttp(options);
        TrustCertificate(options, authora["TrustedCertificate"]);
    });

builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", (ClaimsPrincipal user) => Page(user.Identity?.IsAuthenticated == true
    ? $"""
       <p>Hello, {Encode(user.Identity.Name)}!</p>
       <p><a href="/profile">Your profile</a></p>
       <form method="post" action="/sign-out"><button>Sign out</button></form>
       """
    : """<p>You are not signed in.</p><p><a href="/profile">Sign in</a></p>"""));

// Pages that need a signed-in user: RequireAuthorization sends everyone else to Authora and back.
app.MapGet("/profile", (ClaimsPrincipal user) => Page($"""
    <p>Authora says about you:</p>
    <ul>{string.Concat(user.Claims.Select(claim => $"<li><code>{Encode(claim.Type)}</code>: {Encode(claim.Value)}</li>"))}</ul>
    <p><a href="/">Back</a></p>
    """)).RequireAuthorization();

// Signs out of this application and of Authora.
app.MapPost("/sign-out", () => Results.SignOut(
    new AuthenticationProperties { RedirectUri = "/" },
    [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]));

app.Run();

static IResult Page(string content) => Results.Content(
    $"""<!doctype html><html lang="en"><meta charset="utf-8"><title>Example app</title><h1>Example app</h1>{content}</html>""",
    "text/html");

static string Encode(string? value) => WebUtility.HtmlEncode(value) ?? "";

static void AllowCookiesOverHttp(OpenIdConnectOptions options)
{
    options.CorrelationCookie.SameSite = SameSiteMode.Lax;
    options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.NonceCookie.SameSite = SameSiteMode.Lax;
    options.NonceCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
}

// Trusts only the given certificate for calls to Authora. The certificate is still checked, unlike with a callback that accepts all.
static void TrustCertificate(OpenIdConnectOptions options, string? path)
{
    if (string.IsNullOrEmpty(path))
    {
        return;
    }

    var policy = new X509ChainPolicy
    {
        TrustMode = X509ChainTrustMode.CustomRootTrust,
        RevocationMode = X509RevocationMode.NoCheck
    };

    policy.CustomTrustStore.Add(X509CertificateLoader.LoadCertificateFromFile(path));
    options.BackchannelHttpHandler = new SocketsHttpHandler { SslOptions = { CertificateChainPolicy = policy } };
}
