// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Text.Json;

using Authora.Api.Authentication;
using Authora.Api.Pages.Account;
using Authora.Core.Abstractions;
using Authora.Core.Application.Account.ExportData;
using Authora.Core.Application.Audit;
using Authora.Core.Domain;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Core.Domain.ValueObjects;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that signed-in Users download the data Authora keeps about them at <c>/account/data</c>: everything
///     the export promises, no secrets or hashes, nothing of others, and a limit per User.
/// </summary>
public sealed class AccountDataExportTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Password = "correct-horse-battery-staple";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Page_WithoutSession_RedirectsToSignIn()
    {
        using var response = await _client.GetAsync(DataModel.PagePath, Cancellation);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(SessionAuthenticationHandler.SignInPath, response.Headers.Location?.OriginalString, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_ContainsTheDataOfTheUser_WithoutSecretsOrHashes()
    {
        var (userId, email) = await factory.CreateUserWithPasswordAsync(Password);
        var (_, recoveryCodes) = await factory.EnrollTotpAsync(userId);
        var session = await factory.CreateSessionAsync(
            userId, authenticationMethods: [AuthenticationMethods.Password, AuthenticationMethods.OneTimeCode], device: new SessionDevice("Firefox", "Linux", "203.0.113.42"));
        var providerName = $"IdP {Guid.NewGuid():N}";
        var providerId = (await factory.CreateIdentityProviderAsync(factory.ExternalProviders.Create(), providerName)).Id;
        var subject = $"subject-{Guid.NewGuid():N}";
        await factory.LinkExternalIdentityAsync(userId, providerId, subject);
        var administratorId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var (passwordHash, protectedTotpSecret, emailTokenHash) = await AddDataAsync(userId, administratorId, otherUserId);

        using var response = await PostAsync(session);
        var body = await response.Content.ReadAsStringAsync(Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DataModel.ContentType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.StartsWith("account-data-", response.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var profile = root.GetProperty("profile");
        Assert.Equal(userId, profile.GetProperty("id").GetGuid());
        Assert.Equal(email, profile.GetProperty("email").GetString());
        Assert.True(profile.GetProperty("hasPassword").GetBoolean());
        Assert.Equal("active", profile.GetProperty("state").GetString());

        var link = Assert.Single(root.GetProperty("emailHistory").EnumerateArray());
        Assert.Equal(email.ToLowerInvariant(), link.GetProperty("email").GetString());
        Assert.Equal("emailVerification", link.GetProperty("purpose").GetString());

        var account = Assert.Single(root.GetProperty("externalAccounts").EnumerateArray());
        Assert.Equal(providerName, account.GetProperty("provider").GetString());
        Assert.Equal(subject, account.GetProperty("subject").GetString());

        var passkey = Assert.Single(root.GetProperty("passkeys").EnumerateArray());
        Assert.Equal("Laptop", passkey.GetProperty("name").GetString());
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("authenticator").ValueKind);
        Assert.Equal(recoveryCodes.Count, root.GetProperty("recoveryCodes").GetProperty("unused").GetInt32());

        var device = Assert.Single(root.GetProperty("sessions").EnumerateArray());
        Assert.Equal("203.0.113.42", device.GetProperty("ipAddress").GetString());

        Assert.Equal(JsonValueKind.Array, root.GetProperty("groups").ValueKind);
        Assert.Equal(JsonValueKind.Array, root.GetProperty("apiRoles").ValueKind);
        Assert.Equal(JsonValueKind.Array, root.GetProperty("consents").ValueKind);

        // Of an event where an administrator acted, neither who it was nor their address is included.
        var events = root.GetProperty("auditEvents").EnumerateArray().ToList();
        var byAdministrator = Assert.Single(events, auditEvent => auditEvent.GetProperty("type").GetString() == AuditEventTypes.Users.Updated);
        Assert.Equal(ExportAccountDataService.ActorAnotherUser, byAdministrator.GetProperty("actor").GetString());
        Assert.Equal(JsonValueKind.Null, byAdministrator.GetProperty("ipAddress").ValueKind);
        var byUser = Assert.Single(events, auditEvent => auditEvent.GetProperty("type").GetString() == AuditEventTypes.Account.ProfileUpdated);
        Assert.Equal(ExportAccountDataService.ActorYou, byUser.GetProperty("actor").GetString());
        Assert.Equal("203.0.113.42", byUser.GetProperty("ipAddress").GetString());
        Assert.DoesNotContain(events, auditEvent => auditEvent.GetProperty("targetId").GetString() == otherUserId.ToString());
        Assert.DoesNotContain(administratorId.ToString(), body, StringComparison.Ordinal);

        // No secrets, hashes or tokens.
        Assert.DoesNotContain(passwordHash, body, StringComparison.Ordinal);
        Assert.DoesNotContain(protectedTotpSecret, body, StringComparison.Ordinal);
        Assert.DoesNotContain(emailTokenHash, body, StringComparison.Ordinal);
        Assert.DoesNotContain(session, body, StringComparison.Ordinal);
        Assert.All(recoveryCodes, code => Assert.DoesNotContain(code, body, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("hash", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("publicKey", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("credentialId", body, StringComparison.OrdinalIgnoreCase);

        await using var scope = factory.Services.CreateAsyncScope();
        var exported = Assert.Single(await scope.ServiceProvider.GetRequiredService<AuthoraContext>().AuditEvents.AsNoTracking()
            .Where(auditEvent => auditEvent.Type == AuditEventTypes.Users.DataExported && auditEvent.TargetId == userId.ToString())
            .ToListAsync(Cancellation));
        Assert.Equal(userId, exported.ActorUserId);
        Assert.StartsWith("Session ", exported.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WithAnOldSignIn_NeedsANewOne()
    {
        var (userId, _) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId, signedInAt: DateTime.UtcNow.AddMinutes(-30));

        // The antiforgery token is bound to the User, so one of another Session of theirs works.
        using (var page = await GetAsync(session))
        {
            Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
            Assert.Contains(SessionAuthenticationHandler.SignInPath, page.Headers.Location?.OriginalString, StringComparison.Ordinal);
        }

        using var response = await PostAsync(session, pageSession: await factory.CreateSessionAsync(userId));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(SessionAuthenticationHandler.SignInPath, response.Headers.Location?.OriginalString, StringComparison.Ordinal);
        Assert.Equal(0, await CountExportsAsync(userId));
    }

    [Fact]
    public async Task Export_WithASecondFactorTheSessionLacks_NeedsAStepUp()
    {
        var (userId, _) = await factory.CreateUserWithPasswordAsync(Password);
        await factory.EnrollTotpAsync(userId);
        var session = await factory.CreateSessionAsync(userId);
        var stepUp = $"{StepUpModel.PagePath}?returnUrl={Uri.EscapeDataString(DataModel.PagePath)}";

        using (var page = await GetAsync(session))
        {
            var html = await page.Content.ReadAsStringAsync(Cancellation);

            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains(WebUtility.HtmlEncode(stepUp), html, StringComparison.Ordinal);
            Assert.DoesNotContain("Download my data", html, StringComparison.Ordinal);
        }

        // Sent all the same, with the form of a Session that has the second factor.
        var steppedUp = await factory.CreateSessionAsync(userId, authenticationMethods: [AuthenticationMethods.Password, AuthenticationMethods.OneTimeCode]);

        using (var refused = await PostAsync(session, pageSession: steppedUp))
        {
            Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
            Assert.Null(refused.Content.Headers.ContentDisposition);
            Assert.Contains(WebUtility.HtmlEncode(stepUp), await refused.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        }

        Assert.Equal(0, await CountExportsAsync(userId));

        using var allowed = await PostAsync(steppedUp);
        Assert.Equal(DataModel.ContentType, allowed.Content.Headers.ContentType?.MediaType);
        Assert.Equal(1, await CountExportsAsync(userId));
    }

    [Fact]
    public async Task Export_IsLimitedPerUser()
    {
        var (userId, _) = await factory.CreateUserWithPasswordAsync(Password);
        var session = await factory.CreateSessionAsync(userId);
        var (otherId, _) = await factory.CreateUserWithPasswordAsync(Password);
        var otherSession = await factory.CreateSessionAsync(otherId);

        // The default limit is 3 per minute.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var allowed = await PostAsync(session);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using (var rejected = await PostAsync(session))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        }

        // Another User from the same address has a limit of their own, and the page still opens.
        using (var other = await PostAsync(otherSession))
        {
            Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        }

        using var page = await GetAsync(session);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    // Adds a passkey, an email link and audit events: one of the User, one of an administrator about the User, and one
    // of an administrator about another User. Returns the stored hashes and the protected secret, which must not leak.
    private async Task<(string PasswordHash, string ProtectedTotpSecret, string EmailTokenHash)> AddDataAsync(Guid userId, Guid administratorId, Guid otherUserId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<ISecretHasher>();
        var now = DateTime.UtcNow;

        var user = await context.Users.SingleAsync(user => user.Id == userId, Cancellation);
        var tokenHash = hasher.Hash(Guid.NewGuid().ToString("N"));

        context.Add(Passkey.Create(userId, "Laptop", [1, 2, 3, 4], [5, 6, 7, 8], 0, Guid.Empty, ["internal"], isBackupEligible: true, isBackedUp: true, now));
        context.Add(EmailToken.Create(tokenHash, user, EmailTokenPurpose.EmailVerification, now, TimeSpan.FromHours(1)));
        context.AddRange(
            AuditEvent.Create(AuditEventTypes.Account.ProfileUpdated, AuditOutcome.Succeeded, now, userId, null, "203.0.113.42", AuditTargetTypes.User, userId.ToString(), "Fields: First Name"),
            AuditEvent.Create(AuditEventTypes.Users.Updated, AuditOutcome.Succeeded, now, administratorId, null, "198.51.100.99", AuditTargetTypes.User, userId.ToString(), "Fields: Last Name"),
            AuditEvent.Create(AuditEventTypes.Users.Updated, AuditOutcome.Succeeded, now, administratorId, null, "198.51.100.99", AuditTargetTypes.User, otherUserId.ToString(), "Fields: Last Name"));

        await context.SaveChangesAsync(Cancellation);

        var secret = await context.TotpAuthenticators.Where(authenticator => authenticator.UserId == userId)
            .Select(authenticator => authenticator.ProtectedSecret)
            .SingleAsync(Cancellation);

        return (user.PasswordHash!, secret, tokenHash.Value);
    }

    private async Task<HttpResponseMessage> GetAsync(string sessionToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, DataModel.PagePath);
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

        return await _client.SendAsync(request, Cancellation);
    }

    private async Task<int> CountExportsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthoraContext>().AuditEvents
            .CountAsync(auditEvent => auditEvent.Type == AuditEventTypes.Users.DataExported && auditEvent.TargetId == userId.ToString(), Cancellation);
    }

    // The form comes from the page of another Session of the User, if the one that submits it does not get the form.
    private async Task<HttpResponseMessage> PostAsync(string sessionToken, string? pageSession = null)
    {
        string antiforgeryToken;
        string antiforgeryCookie;

        using (var page = await GetAsync(pageSession ?? sessionToken))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);

            (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, DataModel.PagePath)
        {
            Content = new FormUrlEncodedContent([new("__RequestVerificationToken", antiforgeryToken)])
        };
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}; {antiforgeryCookie}");

        return await _client.SendAsync(request, Cancellation);
    }
}
