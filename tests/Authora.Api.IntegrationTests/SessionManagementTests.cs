// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using Authora.Api.Authentication;
using Authora.Api.Pages.Account;
using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.ValueObjects;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that Users see where they are signed in and end their other Sessions on <c>/account/security</c>, and
///     that administrators list and end single Sessions through the admin API.
/// </summary>
public sealed class SessionManagementTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Password = "correct horse battery staple";

    private const string FirefoxOnWindows = "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:133.0) Gecko/20100101 Firefox/133.0";

    private static readonly SessionDevice Phone = new("Safari", "iOS", "203.0.113.7");

    private static readonly SessionDevice Laptop = new("Firefox", "Windows", "198.51.100.23");

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    [Theory]
    [InlineData(FirefoxOnWindows, "Firefox", "Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.0.0", "Edge", "Windows")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36", "Chrome", "macOS")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Safari/605.1.15", "Safari", "macOS")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1", "Safari", "iOS")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) CriOS/131.0.6778.73 Mobile/15E148 Safari/604.1", "Chrome", "iOS")]
    [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36", "Chrome", "Android")]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0", "Firefox", "Linux")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 OPR/115.0.0.0", "Opera", "Windows")]
    [InlineData("curl/8.5.0", "curl", null)]
    [InlineData("Mozilla/5.0 (compatible)", null, null)]
    [InlineData("<script>alert(1)</script>", null, null)]
    [InlineData("", null, null)]
    [InlineData(null, null, null)]
    public void Device_IsParsedFromUserAgent(string? userAgent, string? browser, string? operatingSystem)
    {
        var device = SessionDevice.FromRequest(userAgent, "2001:db8::1");

        Assert.Equal(browser, device.Browser);
        Assert.Equal(operatingSystem, device.OperatingSystem);
        Assert.Equal("2001:db8::1", device.IpAddress);
    }

    [Fact]
    public void Device_IsCutOffInTheSession()
    {
        var user = User.Create($"{Guid.NewGuid():N}@example.com", "Long", "Device", "hash");
        var device = new SessionDevice(new string('b', 80), new string('o', 80), new string('1', 80));

        var session = Session.Create(user, SecretHash.FromHashedValue(new string('a', 64)), ["pwd"], DateTime.UtcNow, TimeSpan.FromHours(1), device);

        Assert.Equal(SessionDevice.BrowserMaxLength, session.Browser!.Length);
        Assert.Equal(SessionDevice.OperatingSystemMaxLength, session.OperatingSystem!.Length);
        Assert.Equal(SessionDevice.IpAddressMaxLength, session.IpAddress!.Length);
    }

    [Fact]
    public async Task SignIn_RecordsTheDevice()
    {
        var (userId, email) = await factory.CreateUserWithPasswordAsync(Password);

        using (var response = await SignInAsync(email, Password, FirefoxOnWindows))
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        var session = Assert.Single(await GetSessionsAsync(userId));
        Assert.Equal("Firefox", session.Browser);
        Assert.Equal("Windows", session.OperatingSystem);
    }

    [Fact]
    public async Task SecurityPage_ListsActiveSessionsWithDeviceAndClients()
    {
        var userId = await factory.CreateUserAsync();
        var current = await factory.CreateSessionAsync(userId, device: Laptop);
        var other = await factory.CreateSessionAsync(userId, device: Phone);
        var unknown = await factory.CreateSessionAsync(userId);
        var signedOut = await factory.CreateSessionAsync(userId, device: new SessionDevice("Vivaldi", "Linux", null));
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync("openid");

        _ = await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), other);
        await RevokeAsync(await GetSessionIdAsync(signedOut));

        var html = await GetPageHtmlAsync(current);

        Assert.Contains("Firefox on Windows", html, StringComparison.Ordinal);
        Assert.Contains("Safari on iOS", html, StringComparison.Ordinal);
        Assert.Contains("Unknown device", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Vivaldi", html, StringComparison.Ordinal);
        Assert.Contains("203.0.113.7", html, StringComparison.Ordinal);
        Assert.Contains("This device", html, StringComparison.Ordinal);
        Assert.Contains("Sign out all other devices", html, StringComparison.Ordinal);

        // The Session of the request has no sign-out button, the other two have one each.
        Assert.DoesNotContain($"value=\"{await GetSessionIdAsync(current)}\"", html, StringComparison.Ordinal);
        Assert.Contains($"value=\"{await GetSessionIdAsync(other)}\"", html, StringComparison.Ordinal);
        Assert.Contains($"value=\"{await GetSessionIdAsync(unknown)}\"", html, StringComparison.Ordinal);

        // The Client only received a code in the phone's Session so far; it shows once it received tokens.
        Assert.DoesNotContain("Test Client", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignOutOtherSession_RevokesItsTokensAndSendsBackchannelLogout()
    {
        var userId = await factory.CreateUserAsync();
        var current = await factory.CreateSessionAsync(userId, device: Laptop);
        var other = await factory.CreateSessionAsync(userId, device: Phone);
        var otherId = await GetSessionIdAsync(other);
        var (clientId, redirectUri, logoutUri) = await CreateClientWithBackchannelLogoutAsync();

        var tokens = await AuthorizationCodeFlow.ExchangeAsync(
            _client,
            clientId,
            redirectUri,
            await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), other));
        var accessToken = tokens.GetProperty("access_token").GetString()!;

        Assert.Equal(HttpStatusCode.OK, await GetUserInfoAsync(accessToken));
        Assert.Contains("Test Client", await GetPageHtmlAsync(current), StringComparison.Ordinal);

        using (var response = await PostSignOutAsync(current, otherId))
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal($"{SecurityModel.PagePath}?{SecurityModel.SignedOutParameter}", response.Headers.Location!.OriginalString);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, await GetUserInfoAsync(accessToken));
        Assert.Equal(HttpStatusCode.Redirect, await GetPageStatusAsync(other));
        Assert.Equal(HttpStatusCode.OK, await GetPageStatusAsync(current));

        var sessions = await GetSessionsAsync(userId);
        Assert.NotNull(sessions.Single(session => session.Id == otherId).RevokedAt);
        Assert.Null(sessions.Single(session => session.Id != otherId).RevokedAt);

        await factory.DeliverBackchannelLogoutsAsync();

        var received = Assert.Single(factory.BackchannelLogoutHandler.ReceivedFor(logoutUri));
        var (_, claims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, received.LogoutToken!);
        Assert.Equal(userId.ToString(), claims.GetProperty("sub").GetString());
        Assert.Equal(sessions.Single(session => session.Id == otherId).Sid, claims.GetProperty("sid").GetString());

        var auditEvent = Assert.Single(await GetAuditEventsAsync(userId));
        Assert.Equal(userId, auditEvent.ActorUserId);
        Assert.Equal(AuditTargetTypes.User, auditEvent.TargetType);
        Assert.Contains($"Session {otherId}", auditEvent.Details, StringComparison.Ordinal);

        var html = await GetPageHtmlAsync(current, $"?{SecurityModel.SignedOutParameter}");
        Assert.Contains("The device was signed out.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Safari on iOS", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignOutAllOtherDevices_KeepsTheCurrentSession()
    {
        var userId = await factory.CreateUserAsync();
        var current = await factory.CreateSessionAsync(userId, device: Laptop);
        var phone = await factory.CreateSessionAsync(userId, device: Phone);
        var unknown = await factory.CreateSessionAsync(userId);
        var (currentClientId, currentRedirectUri, currentLogoutUri) = await CreateClientWithBackchannelLogoutAsync();
        var (phoneClientId, phoneRedirectUri, phoneLogoutUri) = await CreateClientWithBackchannelLogoutAsync();
        var currentAccessToken = await GetAccessTokenAsync(currentClientId, currentRedirectUri, current);
        var phoneAccessToken = await GetAccessTokenAsync(phoneClientId, phoneRedirectUri, phone);

        Assert.Equal(HttpStatusCode.OK, await GetUserInfoAsync(currentAccessToken));
        Assert.Equal(HttpStatusCode.OK, await GetUserInfoAsync(phoneAccessToken));

        using (var page = await GetPageAsync(current))
        {
            var (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);

            using var request = new HttpRequestMessage(HttpMethod.Post, $"{SecurityModel.PagePath}?handler=SignOutOthers")
            {
                Content = new FormUrlEncodedContent([new("__RequestVerificationToken", antiforgeryToken)])
            };
            request.Headers.Add("Cookie", $"{SessionCookie.Name}={current}; {antiforgeryCookie}");

            using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal($"{SecurityModel.PagePath}?{SecurityModel.SignedOutOthersParameter}", response.Headers.Location!.OriginalString);
        }

        Assert.Equal(HttpStatusCode.OK, await GetPageStatusAsync(current));
        Assert.Equal(HttpStatusCode.Redirect, await GetPageStatusAsync(phone));
        Assert.Equal(HttpStatusCode.Redirect, await GetPageStatusAsync(unknown));

        // Only the Grants of the other Sessions are revoked; the tokens of the current Session keep working.
        Assert.Equal(HttpStatusCode.OK, await GetUserInfoAsync(currentAccessToken));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetUserInfoAsync(phoneAccessToken));

        var currentId = await GetSessionIdAsync(current);
        var sessions = await GetSessionsAsync(userId);
        Assert.All(sessions, session => Assert.Equal(session.Id == currentId, session.RevokedAt is null));
        Assert.Equal(2, (await GetAuditEventsAsync(userId)).Count);

        await factory.DeliverBackchannelLogoutsAsync();

        Assert.Empty(factory.BackchannelLogoutHandler.ReceivedFor(currentLogoutUri));
        var received = Assert.Single(factory.BackchannelLogoutHandler.ReceivedFor(phoneLogoutUri));
        var (_, claims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, received.LogoutToken!);
        var phoneId = await GetSessionIdAsync(phone);
        Assert.Equal(sessions.Single(session => session.Id == phoneId).Sid, claims.GetProperty("sid").GetString());

        var html = await GetPageHtmlAsync(current, $"?{SecurityModel.SignedOutOthersParameter}");
        Assert.Contains("All other devices were signed out.", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Sign out all other devices", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignOutSessionOfAnotherUser_IsNotFound()
    {
        var userId = await factory.CreateUserAsync();
        var current = await factory.CreateSessionAsync(userId);

        // Another Session of the User, so the page has a form with an antiforgery token.
        _ = await factory.CreateSessionAsync(userId);
        var otherUserId = await factory.CreateUserAsync();
        var foreign = await GetSessionIdAsync(await factory.CreateSessionAsync(otherUserId));

        using (var response = await PostSignOutAsync(current, foreign))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using (var response = await PostSignOutAsync(current, Guid.CreateVersion7()))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        Assert.Null(Assert.Single(await GetSessionsAsync(otherUserId)).RevokedAt);
        Assert.Empty(await GetAuditEventsAsync(otherUserId));
    }

    [Fact]
    public async Task SignOutCurrentSession_IsRejected()
    {
        var userId = await factory.CreateUserAsync();
        var current = await factory.CreateSessionAsync(userId);
        _ = await factory.CreateSessionAsync(userId);

        using (var response = await PostSignOutAsync(current, await GetSessionIdAsync(current)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.All(await GetSessionsAsync(userId), session => Assert.Null(session.RevokedAt));
    }

    [Fact]
    public async Task SignOutWithoutAntiforgeryToken_IsRejected()
    {
        var userId = await factory.CreateUserAsync();
        var current = await factory.CreateSessionAsync(userId);
        var other = await GetSessionIdAsync(await factory.CreateSessionAsync(userId));

        foreach (var handler in new[] { "SignOut", "SignOutOthers" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{SecurityModel.PagePath}?handler={handler}")
            {
                Content = new FormUrlEncodedContent([new("sessionId", other.ToString())])
            };
            request.Headers.Add("Cookie", $"{SessionCookie.Name}={current}");

            using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        Assert.All(await GetSessionsAsync(userId), session => Assert.Null(session.RevokedAt));
    }

    [Fact]
    public async Task SignOutWithoutSession_RedirectsToSignIn()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{SecurityModel.PagePath}?handler=SignOutOthers");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(SessionAuthenticationHandler.SignInPath, response.Headers.Location!.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrator_ListsAndEndsASession()
    {
        var userId = await factory.CreateUserAsync();
        var phone = await factory.CreateSessionAsync(userId, device: Phone);
        var laptop = await factory.CreateSessionAsync(userId, device: Laptop);
        var phoneId = await GetSessionIdAsync(phone);
        var (clientId, redirectUri, logoutUri) = await CreateClientWithBackchannelLogoutAsync();

        var tokens = await AuthorizationCodeFlow.ExchangeAsync(
            _client,
            clientId,
            redirectUri,
            await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), phone));

        var adminId = await factory.CreateAdministratorAsync();
        var adminToken = await factory.IssueAccessTokenAsync(adminId, [AdminApiScope.Name]);

        var sessions = await GetSessionsAsAdminAsync(userId, adminToken);
        Assert.Equal(2, sessions.GetArrayLength());

        var listed = sessions.EnumerateArray().Single(session => session.GetProperty("id").GetGuid() == phoneId);
        Assert.Equal("Safari", listed.GetProperty("browser").GetString());
        Assert.Equal("iOS", listed.GetProperty("operatingSystem").GetString());
        Assert.Equal("203.0.113.7", listed.GetProperty("ipAddress").GetString());
        Assert.Equal(["pwd"], listed.GetProperty("authenticationMethods").EnumerateArray().Select(method => method.GetString()));
        var client = Assert.Single(listed.GetProperty("clients").EnumerateArray());
        Assert.Equal(clientId, client.GetProperty("clientId").GetGuid());
        Assert.Equal("Test Client", client.GetProperty("clientName").GetString());

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/sessions/{phoneId}", adminToken));

        Assert.Equal(HttpStatusCode.Unauthorized, await GetUserInfoAsync(tokens.GetProperty("access_token").GetString()!));
        Assert.Equal(HttpStatusCode.Redirect, await GetPageStatusAsync(phone));
        Assert.Equal(HttpStatusCode.OK, await GetPageStatusAsync(laptop));

        var remaining = Assert.Single((await GetSessionsAsAdminAsync(userId, adminToken)).EnumerateArray());
        Assert.Equal(await GetSessionIdAsync(laptop), remaining.GetProperty("id").GetGuid());

        await factory.DeliverBackchannelLogoutsAsync();
        Assert.Single(factory.BackchannelLogoutHandler.ReceivedFor(logoutUri));

        // Idempotent: the Session already ended.
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/sessions/{phoneId}", adminToken));

        var auditEvent = Assert.Single(await GetAuditEventsAsync(userId));
        Assert.Equal(adminId, auditEvent.ActorUserId);
        Assert.Contains($"Session {phoneId}", auditEvent.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Administrator_SessionOfAnotherUserOrUnknownUser_IsNotFound()
    {
        var userId = await factory.CreateUserAsync();
        var otherUserId = await factory.CreateUserAsync();
        var foreign = await GetSessionIdAsync(await factory.CreateSessionAsync(otherUserId));
        var adminToken = await factory.IssueAccessTokenAsync(await factory.CreateAdministratorAsync(), [AdminApiScope.Name]);

        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/sessions/{foreign}", adminToken));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/sessions/{Guid.CreateVersion7()}", adminToken));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Delete, $"/api/users/{Guid.CreateVersion7()}/sessions/{foreign}", adminToken));
        Assert.Equal(HttpStatusCode.NotFound, await SendAsync(HttpMethod.Get, $"/api/users/{Guid.CreateVersion7()}/sessions", adminToken));

        Assert.Null(Assert.Single(await GetSessionsAsync(otherUserId)).RevokedAt);
    }

    [Fact]
    public async Task Administrator_WithoutManageAccess_IsForbidden()
    {
        var userId = await factory.CreateUserAsync();
        var session = await GetSessionIdAsync(await factory.CreateSessionAsync(userId));
        var readerToken = await factory.IssueAccessTokenAsync(await factory.CreateUserAsync(PermissionNames.Users.Read), [AdminApiScope.Name]);

        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Get, $"/api/users/{userId}/sessions", readerToken));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, $"/api/users/{userId}/sessions/{session}", readerToken));

        Assert.Null(Assert.Single(await GetSessionsAsync(userId)).RevokedAt);
    }

    [Fact]
    public async Task ManageAccess_EndSessionOfAdministrator_IsForbidden()
    {
        var administratorId = await factory.CreateAdministratorAsync();
        var session = await GetSessionIdAsync(await factory.CreateSessionAsync(administratorId));
        var token = await factory.IssueAccessTokenAsync(await factory.CreateUserAsync(PermissionNames.Users.ManageAccess), [AdminApiScope.Name]);

        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(HttpMethod.Delete, $"/api/users/{administratorId}/sessions/{session}", token));

        Assert.Null(Assert.Single(await GetSessionsAsync(administratorId)).RevokedAt);
    }

    private async Task<HttpResponseMessage> SignInAsync(string email, string password, string userAgent)
    {
        string antiforgeryToken;
        string antiforgeryCookie;

        using (var page = await _client.GetAsync("/account/login", TestContext.Current.CancellationToken))
        {
            (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "/account/login")
        {
            Content = new FormUrlEncodedContent(
            [
                new("Email", email),
                new("Password", password),
                new("__RequestVerificationToken", antiforgeryToken)
            ])
        };
        request.Headers.Add("Cookie", antiforgeryCookie);
        request.Headers.TryAddWithoutValidation("User-Agent", userAgent);

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> GetPageAsync(string sessionToken, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, SecurityModel.PagePath + query);
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> GetPageHtmlAsync(string sessionToken, string query = "")
    {
        using var response = await GetPageAsync(sessionToken, query);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     Opens the page with a Session: 200 OK while it can be used, a redirect to the sign-in page once it ended.
    /// </summary>
    private async Task<HttpStatusCode> GetPageStatusAsync(string sessionToken)
    {
        using var response = await GetPageAsync(sessionToken);

        return response.StatusCode;
    }

    private async Task<HttpResponseMessage> PostSignOutAsync(string sessionToken, Guid sessionId)
    {
        using var page = await GetPageAsync(sessionToken);
        var (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{SecurityModel.PagePath}?handler=SignOut")
        {
            Content = new FormUrlEncodedContent(
            [
                new("sessionId", sessionId.ToString()),
                new("__RequestVerificationToken", antiforgeryToken)
            ])
        };
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}; {antiforgeryCookie}");

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> GetAccessTokenAsync(Guid clientId, string redirectUri, string sessionToken)
    {
        var code = await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), sessionToken);
        var tokens = await AuthorizationCodeFlow.ExchangeAsync(_client, clientId, redirectUri, code);

        return tokens.GetProperty("access_token").GetString()!;
    }

    private async Task<HttpStatusCode> GetUserInfoAsync(string accessToken)
        => await SendAsync(HttpMethod.Get, "/oauth/userinfo", accessToken);

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string uri, string accessToken)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private async Task<JsonElement> GetSessionsAsAdminAsync(Guid userId, string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/users/{userId}/sessions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private async Task<(Guid ClientId, string RedirectUri, string LogoutUri)> CreateClientWithBackchannelLogoutAsync()
    {
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync("openid");
        var logoutUri = redirectUri.Replace("/callback", "/backchannel-logout", StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var client = await context.Clients.SingleAsync(client => client.Id == clientId, TestContext.Current.CancellationToken);

        client.SetBackchannelLogoutUri(logoutUri, allowHttp: false);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return (clientId, redirectUri, logoutUri);
    }

    private async Task<Guid> GetSessionIdAsync(string sessionToken)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var hash = scope.ServiceProvider.GetRequiredService<ISecretHasher>().Hash(sessionToken);

        return await context.Sessions.Where(session => session.TokenHash == hash).Select(session => session.Id).SingleAsync(TestContext.Current.CancellationToken);
    }

    private async Task RevokeAsync(Guid sessionId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var session = await context.Sessions.SingleAsync(session => session.Id == sessionId, TestContext.Current.CancellationToken);

        session.Revoke(DateTime.UtcNow);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<Session>> GetSessionsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        return await context.Sessions.AsNoTracking().Where(session => session.UserId == userId).ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<List<AuditEvent>> GetAuditEventsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        return await context.AuditEvents.AsNoTracking()
            .Where(auditEvent => auditEvent.Type == AuditEventTypes.Sessions.Revoked && auditEvent.TargetId == userId.ToString())
            .ToListAsync(TestContext.Current.CancellationToken);
    }
}
