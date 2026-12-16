// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;

using Authora.Core.Abstractions;
using Authora.Core.Application.Authorization;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that an administrator who loses the role while their request waits for the privilege lock cannot finish the
///     change.
/// </summary>
public sealed class AdminChangeGuardTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The changes that check the caller under the lock: the method, the path and the body. <c>{user}</c>,
    ///     <c>{provider}</c> and <c>{issuer}</c> exist, <c>{id}</c> does not: the caller is checked first.
    /// </summary>
    public static TheoryData<string, string, string?> Changes() => new()
    {
        { "PUT", "/api/users/{user}", """{ "firstName": "Changed" }""" },
        { "DELETE", "/api/users/{user}", null },
        { "POST", "/api/users/{user}/deactivate", null },
        { "POST", "/api/users/{user}/activate", null },
        { "POST", "/api/users/{user}/unlock", null },
        { "POST", "/api/users/{user}/revoke-sessions", null },
        { "DELETE", "/api/users/{user}/sessions/{id}", null },
        { "PUT", "/api/users/{user}/password", """{ "password": "correct-horse-battery-staple" }""" },
        { "POST", "/api/users/{user}/invitation", null },
        { "POST", "/api/users/{user}/password-reset", null },
        { "POST", "/api/users/{user}/email-verification", null },
        { "POST", "/api/users/{user}/email-verified", null },
        { "PUT", "/api/users/{user}/role", """{ "role": "Administrator" }""" },
        { "DELETE", "/api/users/{user}/role", null },
        { "PUT", "/api/users/{user}/api-roles/{id}", null },
        { "DELETE", "/api/users/{user}/api-roles/{id}", null },
        { "DELETE", "/api/users/{user}/mfa", null },
        { "DELETE", "/api/users/{user}/passkeys/{id}", null },
        { "DELETE", "/api/users/{user}/consents/{id}", null },
        { "DELETE", "/api/users/{user}/external-identities/{id}", null },
        { "PUT", "/api/groups/{id}/members/{user}", null },
        { "PUT", "/api/groups/{id}/api-roles/{id}", null },
        { "POST", "/api/identity-providers", """{ "name": "New", "slug": "new-idp", "preset": "Generic", "issuer": "{issuer}", "clientId": "client" }""" },
        { "PUT", "/api/identity-providers/{provider}", """{ "name": "Changed" }""" }
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public async Task Change_IsForbidden_IfTheCallerLosesTheRoleMeanwhile(string method, string path, string? body)
    {
        var provider = factory.ExternalProviders.Create();
        var (providerId, _) = await factory.CreateIdentityProviderAsync(provider);
        var userId = await factory.CreateUserAsync();
        var callerId = await factory.CreateAdministratorAsync();
        var token = await factory.IssueAccessTokenAsync(callerId, [AdminApiScope.Name]);

        using var request = new HttpRequestMessage(new HttpMethod(method), path
            .Replace("{user}", userId.ToString(), StringComparison.Ordinal)
            .Replace("{provider}", providerId.ToString(), StringComparison.Ordinal)
            .Replace("{id}", Guid.NewGuid().ToString(), StringComparison.Ordinal));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (body is not null)
        {
            request.Content = new StringContent(
                body.Replace("{issuer}", provider.Issuer, StringComparison.Ordinal),
                MediaTypeHeaderValue.Parse("application/json"));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        Task<HttpResponseMessage> sending;

        await using (var transaction = await scope.ServiceProvider.GetRequiredService<IUserRepository>().BeginPrivilegeChangeAsync(Cancellation))
        {
            sending = _client.SendAsync(request, Cancellation);
            await WaitForPrivilegeLockWaiterAsync(context, sending);

            // Like another administrator who removes the role: under the lock the request waits for.
            (await context.Users.SingleAsync(user => user.Id == callerId, Cancellation)).SetRole(null);
            await context.SaveChangesAsync(Cancellation);
            await transaction.CommitAsync(Cancellation);
        }

        using var response = await sending;

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("Only an administrator", await response.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);

        // Nothing was changed or recorded.
        Assert.False(await context.AuditEvents.AnyAsync(auditEvent => auditEvent.ActorUserId == callerId, Cancellation));
    }

    private static async Task WaitForPrivilegeLockWaiterAsync(AuthoraContext context, Task request)
    {
        // A bigint key is split into classid (high half) and objid (low half).
        const long High = AdvisoryLockKeys.Privileges >> 32;
        const long Low = AdvisoryLockKeys.Privileges & 0xFFFF_FFFF;

        while (!await context.Database
            .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND classid::bigint = {High} AND objid::bigint = {Low}) AS \"Value\"")
            .SingleAsync(Cancellation))
        {
            Assert.False(request.IsCompleted, "The request finished without waiting for the privilege lock.");
            await Task.Delay(20, Cancellation);
        }
    }
}
