// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.ChangePassword;
using Authora.Core.Application.Account.ResetPassword;
using Authora.Core.Application.Account.SignOut;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Email;
using Authora.Core.Domain;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the paths that end Sessions also revoke the Grants approved in them, that concurrent sign-outs are
///     recorded once, and that a code of an ended Session cannot be exchanged.
/// </summary>
public sealed class SessionRevocationTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Password = "correct horse battery staple";

    private const string NewPassword = "another correct horse battery";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    [Fact]
    public async Task IdToken_ContainsSidOfTheSession()
    {
        var userId = await factory.CreateUserAsync();
        var sessionToken = await factory.CreateSessionAsync(userId);
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync("openid");

        var code = await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), sessionToken);
        var tokens = await AuthorizationCodeFlow.ExchangeAsync(_client, clientId, redirectUri, code);
        var (_, claims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, tokens.GetProperty("id_token").GetString()!);

        Assert.Equal(Assert.Single(await GetSessionsAsync(userId)).Sid, claims.GetProperty("sid").GetString());
    }

    [Fact]
    public async Task AdminRevokeSessions_RevokesAllSessionsAndGrants()
    {
        var setup = await SetUpSessionWithGrantsAsync();
        await factory.CreateSessionAsync(setup.UserId);

        await SendAsAdminAsync(HttpMethod.Post, $"/api/users/{setup.UserId}/revoke-sessions");

        await AssertEndedAsync(setup);
        Assert.All(await GetSessionsAsync(setup.UserId), session => Assert.NotNull(session.RevokedAt));
        Assert.Equal(1, await CountAuditEventsAsync(setup.UserId, AuditEventTypes.Users.SessionsRevoked));
    }

    [Fact]
    public async Task AdminDeactivate_RevokesGrants()
    {
        var setup = await SetUpSessionWithGrantsAsync();

        await SendAsAdminAsync(HttpMethod.Post, $"/api/users/{setup.UserId}/deactivate");

        await AssertEndedAsync(setup);
    }

    [Fact]
    public async Task AdminDelete_RevokesGrants()
    {
        var setup = await SetUpSessionWithGrantsAsync();

        await SendAsAdminAsync(HttpMethod.Delete, $"/api/users/{setup.UserId}");

        await AssertEndedAsync(setup);
    }

    [Fact]
    public async Task AdminSetPassword_RevokesGrants()
    {
        var setup = await SetUpSessionWithGrantsAsync();

        await SendAsAdminAsync(HttpMethod.Put, $"/api/users/{setup.UserId}/password", new { Password = NewPassword });

        await AssertEndedAsync(setup);
    }

    [Fact]
    public async Task AdminResetMfa_RevokesGrants()
    {
        var setup = await SetUpSessionWithGrantsAsync();
        await factory.EnrollTotpAsync(setup.UserId);

        await SendAsAdminAsync(HttpMethod.Delete, $"/api/users/{setup.UserId}/mfa");

        await AssertEndedAsync(setup);
    }

    [Fact]
    public async Task PasswordReset_RevokesGrants()
    {
        var setup = await SetUpSessionWithGrantsAsync();

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
            var user = await context.Users.SingleAsync(user => user.Id == setup.UserId, TestContext.Current.CancellationToken);
            var link = await scope.ServiceProvider.GetRequiredService<EmailTokenIssuer>()
                .IssueAsync(user, EmailTokenPurpose.PasswordReset, TimeSpan.FromMinutes(10), TestContext.Current.CancellationToken);

            var result = await scope.ServiceProvider.GetRequiredService<ResetPasswordService>()
                .ExecuteAsync(new ResetPasswordRequest(link, NewPassword), TestContext.Current.CancellationToken);

            Assert.Equal(ResetPasswordResult.Reset, result);
        }

        await AssertEndedAsync(setup);
    }

    [Fact]
    public async Task PasswordChange_EndsOtherSessionsOnly()
    {
        var setup = await SetUpSessionWithGrantsAsync();

        // The User changes the password in a second Session, which stays valid.
        await factory.CreateSessionAsync(setup.UserId);
        var current = (await GetSessionsAsync(setup.UserId)).Single(session => session.Id != setup.SessionId);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<ChangePasswordService>().ExecuteAsync(
                setup.UserId,
                current.Id,
                new ChangePasswordRequest(Password, NewPassword),
                TestContext.Current.CancellationToken);

            Assert.Equal(ChangePasswordResult.Changed, result);
        }

        await AssertEndedAsync(setup);
        Assert.Null((await GetSessionsAsync(setup.UserId)).Single(session => session.Id == current.Id).RevokedAt);
    }

    [Fact]
    public async Task SignOutAtTheSameTime_IsRecordedOnce()
    {
        var setup = await SetUpSessionWithGrantsAsync();

        // Like /account/logout in several tabs at once.
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SignOutAsync(setup.SessionToken)));

        await AssertEndedAsync(setup);
        Assert.Equal(1, await CountAuditEventsAsync(setup.UserId, AuditEventTypes.Account.SignedOut));
    }

    [Fact]
    public async Task CodeOfEndedSession_IsRejectedAndCreatesNoGrant()
    {
        var userId = await factory.CreateUserAsync();
        var sessionToken = await factory.CreateSessionAsync(userId);
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync("openid");
        var code = await AuthorizationCodeFlow.GetCodeAsync(_client, AuthorizationCodeFlow.Parameters(clientId, redirectUri, "openid"), sessionToken);

        await SignOutAsync(sessionToken);

        using var content = new FormUrlEncodedContent(
        [
            new("grant_type", "authorization_code"),
            new("client_id", clientId.ToString()),
            new("code", code),
            new("redirect_uri", redirectUri),
            new("code_verifier", AuthorizationCodeFlow.CodeVerifier)
        ]);

        using var response = await _client.PostAsync("/oauth/token", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        Assert.False(await context.Grants.AnyAsync(grant => grant.UserId == userId, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Checks that the Session of the setup and all of its Grants are revoked.
    /// </summary>
    private async Task AssertEndedAsync(SessionSetup setup)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        var session = await context.Sessions.AsNoTracking().SingleAsync(session => session.Id == setup.SessionId, TestContext.Current.CancellationToken);
        Assert.NotNull(session.RevokedAt);

        var grants = await context.Grants.AsNoTracking().Where(grant => grant.SessionId == setup.SessionId).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, grants.Count);
        Assert.All(grants, grant => Assert.NotNull(grant.RevokedAt));
    }

    private async Task<SessionSetup> SetUpSessionWithGrantsAsync()
    {
        var (userId, _) = await factory.CreateUserWithPasswordAsync(Password);
        var sessionToken = await factory.CreateSessionAsync(userId);
        var sessionId = Assert.Single(await GetSessionsAsync(userId)).Id;

        await CreateGrantAsync(userId, sessionId);
        await CreateGrantAsync(userId, sessionId);

        return new SessionSetup(userId, sessionId, sessionToken);
    }

    /// <summary>
    ///     Creates a Grant of a new Client with an Access Token like exchanging a code issued in the Session does.
    /// </summary>
    private async Task CreateGrantAsync(Guid userId, Guid sessionId)
    {
        var (clientId, _) = await factory.CreatePublicClientAsync("openid");

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var secretHasher = scope.ServiceProvider.GetRequiredService<ISecretHasher>();

        var now = DateTime.UtcNow;
        var user = await context.Users.SingleAsync(user => user.Id == userId, TestContext.Current.CancellationToken);
        var client = await context.Clients.SingleAsync(client => client.Id == clientId, TestContext.Current.CancellationToken);

        var code = AuthorizationCode.Create(
            secretHasher.Hash(Guid.NewGuid().ToString()), client, user, sessionId, null, ["openid"], [], "test-challenge", null, now, [AuthenticationMethods.Password], now, TimeSpan.FromMinutes(1));
        var grant = Grant.Create(code, now, TimeSpan.FromDays(1));
        var accessToken = AccessToken.Create(grant.Id, secretHasher.Hash(Guid.NewGuid().ToString()), ["openid"], [AuthoraResource.Id], now, TimeSpan.FromHours(1));

        context.AddRange(code, grant, accessToken);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SignOutAsync(string sessionToken)
    {
        await using var scope = factory.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<SignOutService>().ExecuteAsync(sessionToken, TestContext.Current.CancellationToken);
    }

    private async Task SendAsAdminAsync(HttpMethod method, string uri, object? body = null)
    {
        var accessToken = await factory.IssueAccessTokenAsync(await factory.CreateAdministratorAsync(), [AdminApiScope.Name]);

        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<List<Session>> GetSessionsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        return await context.Sessions.AsNoTracking().Where(session => session.UserId == userId).ToListAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountAuditEventsAsync(Guid userId, string type)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        return await context.AuditEvents.CountAsync(
            auditEvent => auditEvent.TargetType == AuditTargetTypes.User && auditEvent.TargetId == userId.ToString() && auditEvent.Type == type,
            TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     A User with a Session in which two Clients received tokens.
    /// </summary>
    private sealed record SessionSetup(Guid UserId, Guid SessionId, string SessionToken);
}
