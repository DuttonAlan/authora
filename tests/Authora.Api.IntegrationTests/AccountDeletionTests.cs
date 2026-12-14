// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using Authora.Api.Authentication;
using Authora.Api.Pages.Account;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Domain;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that signed-in Users delete their own account at <c>/account/delete</c>: only after a fresh
///     authentication and typing their Email, not as the last administrator, not while the setting is off, and with the
///     same effects as a deletion by an administrator.
/// </summary>
public sealed class AccountDeletionTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Password = "correct-horse-battery-staple";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Page_WithoutSession_RedirectsToSignIn()
    {
        using var response = await _client.GetAsync(DeleteAccountModel.PagePath, Cancellation);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(SessionAuthenticationHandler.SignInPath, response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AccountPage_LinksToTheDeletion()
    {
        var (userId, _) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId);

        using var response = await GetAsync(AccountModel.PagePath, session);
        var html = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Contains($"href=\"{DeleteAccountModel.PagePath}\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"{DataModel.PagePath}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_AnonymizesTheUser_RevokesEverything_NotifiesClients_AndSendsANotice()
    {
        var (userId, email) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId);
        var sessionId = await GetSessionIdAsync(session);
        var (clientId, redirectUri, logoutUri) = await CreateClientWithBackchannelLogoutAsync();
        var providerId = (await factory.CreateIdentityProviderAsync(factory.ExternalProviders.Create(), $"IdP {Guid.NewGuid():N}")).Id;
        await factory.LinkExternalIdentityAsync(userId, providerId, $"subject-{Guid.NewGuid():N}");

        var tokens = await AuthorizationCodeFlow.ExchangeAsync(
            _client,
            clientId,
            redirectUri,
            await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), session));
        var accessToken = tokens.GetProperty("access_token").GetString()!;
        Assert.Equal(HttpStatusCode.OK, await GetUserInfoAsync(accessToken));

        // With an authenticator app, the deletion needs a Session in which the User completed it.
        await factory.EnrollTotpAsync(userId);
        var steppedUp = await factory.CreateSessionAsync(userId, authenticationMethods: [AuthenticationMethods.Password, AuthenticationMethods.OneTimeCode]);

        // The case of the Email does not matter.
        using var response = await PostAsync(DeleteAccountModel.PagePath, steppedUp, email.ToUpperInvariant());
        var html = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Account deleted", html, StringComparison.Ordinal);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith($"{SessionCookie.Name}=;", StringComparison.Ordinal));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

            var user = await context.Users.AsNoTracking().SingleAsync(user => user.Id == userId, Cancellation);
            Assert.Equal(UserState.Deleted, user.State);
            Assert.NotEqual(email, user.Email);
            Assert.Null(user.PasswordHash);

            Assert.All(await context.Sessions.AsNoTracking().Where(s => s.UserId == userId).ToListAsync(Cancellation), s => Assert.NotNull(s.RevokedAt));
            Assert.False(await context.ExternalIdentities.AnyAsync(identity => identity.UserId == userId, Cancellation));
            Assert.False(await context.TotpAuthenticators.AnyAsync(authenticator => authenticator.UserId == userId, Cancellation));
            Assert.False(await context.RecoveryCodes.AnyAsync(code => code.UserId == userId, Cancellation));
            Assert.False(await context.Consents.AnyAsync(consent => consent.UserId == userId, Cancellation));

            var deleted = Assert.Single(await context.AuditEvents.AsNoTracking()
                .Where(auditEvent => auditEvent.Type == AuditEventTypes.Users.SelfDeleted && auditEvent.TargetId == userId.ToString())
                .ToListAsync(Cancellation));
            Assert.Equal(AuditOutcome.Succeeded, deleted.Outcome);
            Assert.Equal(userId, deleted.ActorUserId);
            Assert.StartsWith("Session ", deleted.Details, StringComparison.Ordinal);
        }

        // Tokens and Sessions no longer work.
        Assert.Equal(HttpStatusCode.Unauthorized, await GetUserInfoAsync(accessToken));

        using (var page = await GetAsync(AccountModel.PagePath, session))
        {
            Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        }

        // The Client of the first Session learns that it ended.
        await factory.DeliverBackchannelLogoutsAsync();
        var received = Assert.Single(factory.BackchannelLogoutHandler.ReceivedFor(logoutUri));
        var (_, claims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, received.LogoutToken!);
        Assert.Equal(userId.ToString(), claims.GetProperty("sub").GetString());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var sid = await scope.ServiceProvider.GetRequiredService<AuthoraContext>().Sessions
                .Where(s => s.Id == sessionId).Select(s => s.Sid).SingleAsync(Cancellation);
            Assert.Equal(sid, claims.GetProperty("sid").GetString());
        }

        // The notice goes to the address the account had.
        var notice = Assert.Single(await factory.EmailSender.WaitForAsync(email));
        Assert.Equal("Your account was deleted", notice.Subject);
        Assert.Contains(email, notice.TextBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("someone-else@example.com")]
    public async Task Delete_WithoutTheEmailAsConfirmation_KeepsTheAccount(string confirmation)
    {
        var (userId, _) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId);

        using var response = await PostAsync(DeleteAccountModel.PagePath, session, confirmation);
        var html = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(DeleteAccountModel.WrongConfirmationMessage, html, StringComparison.Ordinal);
        Assert.Equal(UserState.Active, (await GetUserAsync(userId)).State);
        Assert.Empty(await GetSelfDeletedEventsAsync(userId));
    }

    [Fact]
    public async Task Delete_AfterAnOldSignIn_AsksToSignInAgain()
    {
        var (userId, email) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId, signedInAt: DateTime.UtcNow.AddMinutes(-30));

        using (var page = await GetAsync(DeleteAccountModel.PagePath, session))
        {
            Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
            Assert.StartsWith(SessionAuthenticationHandler.SignInPath, page.Headers.Location?.OriginalString, StringComparison.Ordinal);
        }

        using (var post = await PostAsync(DeleteAccountModel.PagePath, session, email, tokenPath: AccountModel.PagePath))
        {
            Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
            Assert.StartsWith(SessionAuthenticationHandler.SignInPath, post.Headers.Location?.OriginalString, StringComparison.Ordinal);
        }

        Assert.Equal(UserState.Active, (await GetUserAsync(userId)).State);
    }

    [Fact]
    public async Task Delete_WithASecondFactorTheSessionLacks_NeedsAStepUp()
    {
        var (userId, email) = await factory.CreateUserWithPasswordAsync(Password);
        await factory.EnrollTotpAsync(userId);
        var session = await factory.CreateSessionAsync(userId, authenticationMethods: [AuthenticationMethods.Password]);
        var stepUp = $"{StepUpModel.PagePath}?returnUrl={Uri.EscapeDataString(DeleteAccountModel.PagePath)}";

        using (var page = await GetAsync(DeleteAccountModel.PagePath, session))
        {
            var html = await page.Content.ReadAsStringAsync(Cancellation);

            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(stepUp), html, StringComparison.Ordinal);
            Assert.DoesNotContain("name=\"Confirmation\"", html, StringComparison.Ordinal);
        }

        using (var post = await PostAsync(DeleteAccountModel.PagePath, session, email, tokenPath: AccountModel.PagePath))
        {
            Assert.Equal(HttpStatusCode.OK, post.StatusCode);
            Assert.DoesNotContain("Account deleted", await post.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        }

        Assert.Equal(UserState.Active, (await GetUserAsync(userId)).State);
        Assert.Empty(await GetSelfDeletedEventsAsync(userId));
    }

    [Fact]
    public async Task Delete_AsTheLastAdministrator_IsRejected()
    {
        var administrator = await factory.CreateAdministratorAsync();
        var email = (await GetUserAsync(administrator)).Email;
        var session = await factory.CreateSessionAsync(administrator);

        try
        {
            using (var page = await GetAsync(DeleteAccountModel.PagePath, session))
            {
                var html = await page.Content.ReadAsStringAsync(Cancellation);

                Assert.Equal(HttpStatusCode.OK, page.StatusCode);
                Assert.Contains("You are the only administrator", html, StringComparison.Ordinal);
            }

            // The form is not shown, but a request that sends it anyway is rejected like in the admin API.
            using (var post = await PostAsync(DeleteAccountModel.PagePath, session, email, tokenPath: AccountModel.PagePath))
            {
                Assert.Equal(HttpStatusCode.Conflict, post.StatusCode);
                Assert.Contains("You are the only administrator", await post.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
            }

            Assert.Equal(UserState.Active, (await GetUserAsync(administrator)).State);

            // With another administrator, they can.
            var other = await factory.CreateAdministratorAsync();

            using (var post = await PostAsync(DeleteAccountModel.PagePath, session, email))
            {
                Assert.Equal(HttpStatusCode.OK, post.StatusCode);
                Assert.Contains("Account deleted", await post.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
            }

            Assert.Equal(UserState.Deleted, (await GetUserAsync(administrator)).State);

            await factory.RemoveRolesAsync(other);
        }
        finally
        {
            await factory.RemoveRolesAsync(administrator);
        }
    }

    [Fact]
    public async Task Delete_WhileTurnedOff_IsNotOffered()
    {
        var (userId, email) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId);

        await SetAccountDeletionAsync(false);

        try
        {
            using (var account = await GetAsync(AccountModel.PagePath, session))
            {
                Assert.DoesNotContain($"href=\"{DeleteAccountModel.PagePath}\"", await account.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
            }

            using (var page = await GetAsync(DeleteAccountModel.PagePath, session))
            {
                Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
            }

            using (var post = await PostAsync(DeleteAccountModel.PagePath, session, email, tokenPath: AccountModel.PagePath))
            {
                Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
            }

            Assert.Equal(UserState.Active, (await GetUserAsync(userId)).State);
        }
        finally
        {
            await SetAccountDeletionAsync(true);
        }
    }

    [Fact]
    public async Task Setting_IsChangedThroughTheAdminApi_AndKeptWhenLeftOut()
    {
        var administrator = await factory.CreateAdministratorAsync();
        var token = await factory.IssueAccessTokenAsync(administrator, [AdminApiScope.Name]);

        try
        {
            using (var off = await SendAsync(token, HttpMethod.Put, new { enabled = false, requireApproval = false, allowAccountDeletion = false }))
            {
                Assert.Equal(HttpStatusCode.NoContent, off.StatusCode);
            }

            using (var unchanged = await SendAsync(token, HttpMethod.Put, new { enabled = false, requireApproval = true }))
            {
                Assert.Equal(HttpStatusCode.NoContent, unchanged.StatusCode);
            }

            using var get = await SendAsync(token, HttpMethod.Get);
            var policy = await get.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Cancellation);

            Assert.False(policy.GetProperty("allowAccountDeletion").GetBoolean());
            Assert.True(policy.GetProperty("requireApproval").GetBoolean());
        }
        finally
        {
            await SetAccountDeletionAsync(true);

            // Other tests count the administrators.
            await factory.RemoveRolesAsync(administrator);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(string token, HttpMethod method, object? body = null)
    {
        using var request = new HttpRequestMessage(method, "/api/registration-policy");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request, Cancellation);
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string sessionToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

        return await _client.SendAsync(request, Cancellation);
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string sessionToken, string confirmation, string? tokenPath = null)
    {
        string antiforgeryToken;
        string antiforgeryCookie;

        using (var page = await GetAsync(tokenPath ?? path, sessionToken))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);

            (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(
            [
                new("Confirmation", confirmation),
                new("__RequestVerificationToken", antiforgeryToken)
            ])
        };
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}; {antiforgeryCookie}");

        return await _client.SendAsync(request, Cancellation);
    }

    private async Task<HttpStatusCode> GetUserInfoAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/oauth/userinfo");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _client.SendAsync(request, Cancellation);

        return response.StatusCode;
    }

    private async Task<(Guid ClientId, string RedirectUri, string LogoutUri)> CreateClientWithBackchannelLogoutAsync()
    {
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync("openid");
        var logoutUri = redirectUri.Replace("/callback", "/backchannel-logout", StringComparison.Ordinal);

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var client = await context.Clients.SingleAsync(client => client.Id == clientId, Cancellation);

        client.SetBackchannelLogoutUri(logoutUri, allowHttp: false);
        await context.SaveChangesAsync(Cancellation);

        return (clientId, redirectUri, logoutUri);
    }

    private async Task<Guid> GetSessionIdAsync(string sessionToken)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var hash = scope.ServiceProvider.GetRequiredService<Core.Abstractions.ISecretHasher>().Hash(sessionToken);

        return await context.Sessions.Where(session => session.TokenHash == hash).Select(session => session.Id).SingleAsync(Cancellation);
    }

    private async Task<User> GetUserAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthoraContext>().Users.AsNoTracking().SingleAsync(user => user.Id == userId, Cancellation);
    }

    private async Task<List<AuditEvent>> GetSelfDeletedEventsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthoraContext>().AuditEvents.AsNoTracking()
            .Where(auditEvent => auditEvent.Type == AuditEventTypes.Users.SelfDeleted && auditEvent.TargetId == userId.ToString())
            .ToListAsync(Cancellation);
    }

    private async Task SetAccountDeletionAsync(bool allowed)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        var policy = await context.RegistrationPolicies.SingleOrDefaultAsync(Cancellation)
            ?? context.Add(RegistrationPolicy.CreateDefault()).Entity;
        policy.Update(policy.Enabled, requireApproval: false, allowed);

        await context.SaveChangesAsync(Cancellation);
    }
}
