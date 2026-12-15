// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Authora.Api.Authentication;
using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that a third-party Client gets a custom User attribute only after the User approved it: the consent
///     screen lists the attributes, and one that a Scope releases later is held back until the User is asked again.
/// </summary>
public sealed class AttributeConsentTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Secret = "attribute-consent-test-secret-0123456789";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConsentScreen_ListsTheReleasedAttributes_AndTheConsentNamesThem()
    {
        var setup = await SetUpAsync();

        using (var screen = await AuthorizationCodeFlow.GetAsync(_client, setup.Parameters, setup.Session))
        {
            var html = await screen.Content.ReadAsStringAsync(Cancellation);

            Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
            Assert.Contains("It also receives this information about you:", html, StringComparison.Ordinal);
            Assert.Contains($"<strong>Display {setup.Department}</strong>", html, StringComparison.Ordinal);
            Assert.DoesNotContain(setup.Salary, html, StringComparison.Ordinal);
            Assert.Single(AuthorizationCodeFlow.ReadShownAttributes(html));
        }

        await AuthorizationCodeFlow.GetCodeAsync(_client, setup.Parameters, setup.Session);

        // Remembered: no screen the second time.
        await AuthorizationCodeFlow.GetCodeWithoutConsentAsync(_client, setup.Parameters, setup.Session);

        var consent = Assert.Single((await GetJsonAsync($"/api/users/{setup.UserId}/consents", setup.AdminToken)).EnumerateArray());
        var attribute = Assert.Single(consent.GetProperty("attributes").EnumerateArray());
        Assert.Equal(setup.Department, attribute.GetProperty("name").GetString());
        Assert.Equal($"Display {setup.Department}", attribute.GetProperty("displayName").GetString());

        using var request = new HttpRequestMessage(HttpMethod.Get, "/account/consents");
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={setup.Session}");
        using var page = await _client.SendAsync(request, Cancellation);
        Assert.Contains($"Display {setup.Department}", await page.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);

        var granted = Assert.Single(await GetGrantedEventsAsync(setup.UserId));
        Assert.Contains($"added User attributes '{setup.Department}'", granted, StringComparison.Ordinal);
        Assert.DoesNotContain("Sales", granted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AttributeAddedToAScope_IsHeldBackEverywhere_UntilTheUserApprovesIt()
    {
        var setup = await SetUpAsync();

        var tokens = await ExchangeAsync(setup, await AuthorizationCodeFlow.GetCodeAsync(_client, setup.Parameters, setup.Session));
        var jwtTokens = await ExchangeAsync(setup, await GetCodeForApiAsync(setup, setup.JwtApi));
        var opaque = (await ExchangeAsync(setup, await GetCodeForApiAsync(setup, setup.OpaqueApi))).GetProperty("access_token").GetString()!;

        await ReleaseAsync(setup, setup.Department, setup.Salary);

        // What the Client holds already: the approved attribute stays, the new one is missing.
        AssertReleased(setup, await GetUserInfoAsync(tokens), withSalary: false);
        AssertReleased(setup, await IntrospectAsync(setup.OpaqueApiId, opaque), withSalary: false);

        var refreshed = await RefreshAsync(setup, jwtTokens.GetProperty("refresh_token").GetString()!);
        AssertReleased(setup, (await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, refreshed.GetProperty("access_token").GetString()!)).Claims, withSalary: false);

        if (refreshed.TryGetProperty("id_token", out var idToken))
        {
            AssertReleased(setup, (await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, idToken.GetString()!)).Claims, withSalary: false);
        }

        // The Client cannot get it silently.
        var silent = new Dictionary<string, string?>(setup.Parameters) { ["prompt"] = "none" };

        using (var refused = await AuthorizationCodeFlow.GetAsync(_client, silent, setup.Session))
        {
            Assert.Equal("consent_required", QueryHelpers.ParseQuery(refused.Headers.Location!.Query)["error"].Single());
        }

        // Asked again, although every Scope is approved.
        var code = await AuthorizationCodeFlow.GetCodeAsync(_client, setup.Parameters, setup.Session);
        var approved = await ExchangeAsync(setup, code);

        AssertReleased(setup, (await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, approved.GetProperty("id_token").GetString()!)).Claims, withSalary: true);
        AssertReleased(setup, await GetUserInfoAsync(approved), withSalary: true);
        AssertReleased(setup, await IntrospectAsync(setup.OpaqueApiId, opaque), withSalary: true);

        await AuthorizationCodeFlow.GetCodeWithoutConsentAsync(_client, setup.Parameters, setup.Session);

        var granted = await GetGrantedEventsAsync(setup.UserId);
        Assert.Equal(2, granted.Count);
        Assert.Contains($"added User attributes '{setup.Salary}'", granted[1], StringComparison.Ordinal);
        Assert.DoesNotContain("added Scopes", granted[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AttributeAddedWhileTheScreenIsOpen_ShowsTheScreenAgain()
    {
        var setup = await SetUpAsync();

        string html;
        string antiforgeryToken;
        string antiforgeryCookie;

        using (var screen = await AuthorizationCodeFlow.GetAsync(_client, setup.Parameters, setup.Session))
        {
            html = await screen.Content.ReadAsStringAsync(Cancellation);
            (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(screen);
        }

        await ReleaseAsync(setup, setup.Department, setup.Salary);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth/authorize")
        {
            Content = new FormUrlEncodedContent(setup.Parameters
                .Select(parameter => KeyValuePair.Create(parameter.Key, parameter.Value!))
                .Concat(AuthorizationCodeFlow.ReadShownAttributes(html).Select(id => KeyValuePair.Create("shown_attribute", id)))
                .Append(new("decision", "allow"))
                .Append(new("__RequestVerificationToken", antiforgeryToken)))
        };
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={setup.Session}; {antiforgeryCookie}");
        using var response = await _client.SendAsync(request, Cancellation);

        // No code, and nothing is remembered: the User has not seen the attribute yet.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains($"Display {setup.Salary}", await response.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        Assert.Empty(await GetGrantedEventsAsync(setup.UserId));
    }

    private static void AssertReleased(Setup setup, JsonElement claims, bool withSalary)
    {
        Assert.Equal("Sales", claims.GetProperty(setup.Department).GetString());
        Assert.Equal(withSalary, claims.TryGetProperty(setup.Salary, out _));
    }

    // A third-party Client with a Scope that releases the department, which two APIs serve. The User also has a salary,
    // which no Scope releases yet.
    private async Task<Setup> SetUpAsync()
    {
        var adminToken = await factory.IssueAccessTokenAsync(await factory.CreateAdministratorAsync(), [AdminApiScope.Name]);
        var department = $"department_{Guid.NewGuid():N}";
        var salary = $"salary_{Guid.NewGuid():N}";
        var scopeName = $"hr_{Guid.NewGuid():N}";

        foreach (var name in new[] { department, salary })
        {
            using var created = await SendAsync(HttpMethod.Post, "/api/user-attributes", adminToken, new { name, displayName = $"Display {name}", type = "String" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        Guid scopeId;

        using (var created = await SendAsync(HttpMethod.Post, "/api/scopes", adminToken, new { name = scopeName, displayName = "HR", releasedAttributes = new[] { department } }))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            scopeId = (await created.Content.ReadFromJsonAsync<JsonElement>(Cancellation)).GetProperty("id").GetGuid();
        }

        var userId = await factory.CreateUserAsync();

        using (var set = await SendAsync(
            HttpMethod.Put, $"/api/users/{userId}", adminToken, new { attributes = new Dictionary<string, string> { [department] = "Sales", [salary] = "Secret" } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        var (jwtApi, _) = await CreateApiAsync(scopeName, AccessTokenFormat.Jwt);
        var (opaqueApi, opaqueApiId) = await CreateApiAsync(scopeName, AccessTokenFormat.Opaque);
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync("openid", "offline_access", scopeName);
        var parameters = AuthorizationCodeFlow.Parameters(clientId, redirectUri, $"openid {scopeName}");

        return new Setup(adminToken, userId, await factory.CreateSessionAsync(userId), department, salary, scopeId, clientId, redirectUri, parameters, jwtApi, opaqueApi, opaqueApiId);
    }

    private async Task ReleaseAsync(Setup setup, params string[] releasedAttributes)
    {
        using var response = await SendAsync(HttpMethod.Put, $"/api/scopes/{setup.ScopeId}", setup.AdminToken, new { releasedAttributes });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<string> GetCodeForApiAsync(Setup setup, string resource)
        => await AuthorizationCodeFlow.GetCodeWithoutConsentAsync(
            _client, new Dictionary<string, string?>(setup.Parameters) { ["resource"] = resource }, setup.Session);

    private async Task<JsonElement> ExchangeAsync(Setup setup, string code)
        => await AuthorizationCodeFlow.ExchangeAsync(_client, setup.ClientId, setup.RedirectUri, code);

    private async Task<JsonElement> RefreshAsync(Setup setup, string refreshToken)
    {
        using var content = new FormUrlEncodedContent(
        [
            new("grant_type", "refresh_token"),
            new("client_id", setup.ClientId.ToString()),
            new("refresh_token", refreshToken)
        ]);
        using var response = await _client.PostAsync("/oauth/token", content, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
    }

    private async Task<JsonElement> GetUserInfoAsync(JsonElement tokens) => await GetJsonAsync("/oauth/userinfo", tokens.GetProperty("access_token").GetString()!);

    private async Task<JsonElement> IntrospectAsync(Guid apiId, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth/introspect") { Content = new FormUrlEncodedContent([new("token", token)]) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{apiId}:{Secret}")));
        using var response = await _client.SendAsync(request, Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
    }

    private async Task<(string Identifier, Guid Id)> CreateApiAsync(string servedScope, AccessTokenFormat format)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        var identifier = $"https://{Guid.NewGuid():N}.example.com/api";
        var api = Client.Create("Consent API", ClientType.Confidential);
        api.AddSecret(scope.ServiceProvider.GetRequiredService<ISecretHasher>().Hash(Secret), DateTime.UtcNow, expiresAt: null);
        api.SetResourceIdentifier(identifier, allowHttp: false);
        api.SetAccessTokenFormat(format);
        api.ServeScope(await context.Scopes.SingleAsync(served => served.Name == servedScope, Cancellation));

        context.Clients.Add(api);
        await context.SaveChangesAsync(Cancellation);

        return (identifier, api.Id);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string accessToken, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await _client.SendAsync(request, Cancellation);
    }

    private async Task<JsonElement> GetJsonAsync(string path, string accessToken)
    {
        using var response = await SendAsync(HttpMethod.Get, path, accessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);
    }

    private async Task<List<string>> GetGrantedEventsAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<AuthoraContext>().AuditEvents.AsNoTracking()
            .Where(auditEvent => auditEvent.Type == AuditEventTypes.Consents.Granted && auditEvent.ActorUserId == userId)
            .OrderBy(auditEvent => auditEvent.OccurredAt)
            .Select(auditEvent => auditEvent.Details!)
            .ToListAsync(Cancellation);
    }

    private sealed record Setup(
        string AdminToken,
        Guid UserId,
        string Session,
        string Department,
        string Salary,
        Guid ScopeId,
        Guid ClientId,
        string RedirectUri,
        Dictionary<string, string?> Parameters,
        string JwtApi,
        string OpaqueApi,
        Guid OpaqueApiId);
}
