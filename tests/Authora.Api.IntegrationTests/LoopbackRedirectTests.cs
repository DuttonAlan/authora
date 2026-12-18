// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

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
///     Checks that a registered loopback Redirect URI is accepted with any port (RFC 8252, Section 7.3), and that
///     everything else is still compared exactly.
/// </summary>
public sealed class LoopbackRedirectTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Registered = "http://127.0.0.1/callback";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Registered, "http://127.0.0.1:49152/callback")]
    [InlineData(Registered, "http://127.0.0.1:65535/callback")]
    [InlineData(Registered, Registered)]
    [InlineData("http://127.0.0.1:8080/callback", "http://127.0.0.1:49152/callback")]
    [InlineData("http://127.0.0.1:8080/callback", Registered)]
    [InlineData("http://[::1]/callback", "http://[::1]:49152/callback")]
    [InlineData("http://127.0.0.1", "http://127.0.0.1:49152")]
    [InlineData("http://127.0.0.1/callback?a=1", "http://127.0.0.1:49152/callback?a=1")]
    public async Task AnyPort_IsAccepted_AtAuthorizeAndToken(string registered, string requested)
    {
        var clientId = await CreateClientAsync(ClientType.Public, registered);
        var session = await factory.CreateSessionAsync(await factory.CreateUserAsync());
        var parameters = AuthorizationCodeFlow.Parameters(clientId, requested, "openid");

        using var response = await AuthorizationCodeFlow.AllowAsync(_client, parameters, parameters, session);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);
        Assert.StartsWith(requested, response.Headers.Location!.OriginalString, StringComparison.Ordinal);

        var code = QueryHelpers.ParseQuery(response.Headers.Location.Query)["code"].Single()!;
        var tokens = await AuthorizationCodeFlow.ExchangeAsync(_client, clientId, requested, code);

        Assert.True(tokens.TryGetProperty("access_token", out _));
    }

    [Fact]
    public async Task AnyPort_IsAccepted_ForConfidentialClients()
    {
        var clientId = await CreateClientAsync(ClientType.Confidential, Registered);

        Assert.Equal(HttpStatusCode.OK, await AuthorizeAsync(clientId, "http://127.0.0.1:49152/callback"));
    }

    [Theory]
    [InlineData(Registered, "http://127.0.0.2:8080/callback")]
    [InlineData(Registered, "http://127.1:8080/callback")]
    [InlineData(Registered, "http://[::1]:8080/callback")]
    [InlineData("http://[::1]/callback", "http://127.0.0.1:8080/callback")]
    [InlineData("http://[::1]/callback", "http://[0::1]:8080/callback")]
    [InlineData(Registered, "http://localhost:8080/callback")]
    [InlineData(Registered, "http://attacker.example.com:8080/callback")]
    [InlineData(Registered, "http://127.0.0.1.example.com:8080/callback")]
    [InlineData(Registered, "https://127.0.0.1:8080/callback")]
    [InlineData(Registered, "HTTP://127.0.0.1:8080/callback")]
    [InlineData(Registered, "http://127.0.0.1:8080/other")]
    [InlineData(Registered, "http://127.0.0.1:8080/Callback")]
    [InlineData(Registered, "http://127.0.0.1:8080/callback/")]
    [InlineData(Registered, "http://127.0.0.1:8080/x/../callback")]
    [InlineData(Registered, "http://127.0.0.1:8080/callback?a=1")]
    [InlineData("http://127.0.0.1/callback?a=1", "http://127.0.0.1:8080/callback?a=2")]
    [InlineData("http://127.0.0.1/callback?a=1", "http://127.0.0.1:8080/callback")]
    [InlineData(Registered, "http://127.0.0.1:8080/callback#fragment")]
    [InlineData(Registered, "http://user@127.0.0.1:8080/callback")]
    [InlineData(Registered, "http://127.0.0.1:8080@attacker.example.com/callback")]
    [InlineData(Registered, "http://127.0.0.1:/callback")]
    [InlineData(Registered, "http://127.0.0.1:0/callback")]
    [InlineData(Registered, "http://127.0.0.1:65536/callback")]
    [InlineData(Registered, "http://127.0.0.1:8080/callback\n")]
    [InlineData(Registered, " http://127.0.0.1:8080/callback")]
    [InlineData("https://127.0.0.1/callback", "https://127.0.0.1:8080/callback")]
    [InlineData("https://app.example.com/callback", "https://app.example.com:8443/callback")]
    public async Task AnyOtherDifference_IsRejected(string registered, string requested)
    {
        var clientId = await CreateClientAsync(ClientType.Public, registered);

        Assert.Equal(HttpStatusCode.BadRequest, await AuthorizeAsync(clientId, requested));
    }

    [Fact]
    public async Task OmittedRedirectUri_IsRejected_IfTheOnlyOneIsLoopback()
    {
        var loopback = await CreateClientAsync(ClientType.Public, "http://127.0.0.1:8080/callback");
        var https = await CreateClientAsync(ClientType.Public, "https://app.example.com/callback");

        Assert.Equal(HttpStatusCode.BadRequest, await AuthorizeAsync(loopback, redirectUri: null));
        Assert.Equal(HttpStatusCode.OK, await AuthorizeAsync(https, redirectUri: null));
    }

    [Fact]
    public async Task TokenRequest_WithAnotherPortThanTheAuthorizationRequest_IsRejected()
    {
        var clientId = await CreateClientAsync(ClientType.Public, Registered);
        var session = await factory.CreateSessionAsync(await factory.CreateUserAsync());
        var parameters = AuthorizationCodeFlow.Parameters(clientId, "http://127.0.0.1:50001/callback", "openid");
        var code = await AuthorizationCodeFlow.GetCodeAsync(_client, parameters, session);

        using var content = new FormUrlEncodedContent(
        [
            new("grant_type", "authorization_code"),
            new("client_id", clientId.ToString()),
            new("code", code),
            new("redirect_uri", "http://127.0.0.1:50002/callback"),
            new("code_verifier", AuthorizationCodeFlow.CodeVerifier)
        ]);
        using var response = await _client.PostAsync("/oauth/token", content, Cancellation);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Cancellation);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task PostLogoutRedirectUri_StaysExact()
    {
        const string registered = "http://127.0.0.1:8080/signed-out";
        var clientId = await CreateClientAsync(ClientType.Public, Registered);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
            var client = await context.Clients.SingleAsync(client => client.Id == clientId, Cancellation);

            // Differing only in the port, they are two entries.
            client.AddPostLogoutRedirectUri(registered);
            client.AddPostLogoutRedirectUri("http://127.0.0.1:8081/signed-out");
            Assert.Equal(2, client.PostLogoutRedirectUris.Count);

            await context.SaveChangesAsync(Cancellation);
        }

        async Task<HttpStatusCode> LogoutAsync(string uri)
        {
            using var response = await _client.GetAsync(
                QueryHelpers.AddQueryString(
                    "/oauth/logout",
                    new Dictionary<string, string?> { ["client_id"] = clientId.ToString(), ["post_logout_redirect_uri"] = uri }),
                Cancellation);

            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.SeeOther, await LogoutAsync(registered));
        Assert.Equal(HttpStatusCode.BadRequest, await LogoutAsync("http://127.0.0.1:9090/signed-out"));
    }

    [Fact]
    public async Task AdminApi_DoesNotRegisterTheSameUriWithAnotherPort_AndRemovesOnlyTheRegisteredValue()
    {
        var token = await factory.IssueAccessTokenAsync(await factory.CreateAdministratorAsync(), [AdminApiScope.Name]);
        var clientId = await CreateClientAsync(ClientType.Public, Registered);
        const string otherPort = "http://127.0.0.1:8080/callback";

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Post, "redirect-uris", new { uri = otherPort }));
        Assert.Equal([Registered], await GetRedirectUrisAsync(clientId));

        // The other loopback address is another host.
        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Post, "redirect-uris", new { uri = "http://[::1]/callback" }));
        Assert.Equal(2, (await GetRedirectUrisAsync(clientId)).Count);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Delete, $"redirect-uris?uri={Uri.EscapeDataString(otherPort)}"));
        Assert.Equal(2, (await GetRedirectUrisAsync(clientId)).Count);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Delete, $"redirect-uris?uri={Uri.EscapeDataString(Registered)}"));
        Assert.Equal(["http://[::1]/callback"], await GetRedirectUrisAsync(clientId));

        async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, object? body = null)
        {
            using var request = new HttpRequestMessage(method, $"/api/clients/{clientId}/{path}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Content = body is null ? null : JsonContent.Create(body);
            using var response = await _client.SendAsync(request, Cancellation);

            return response.StatusCode;
        }
    }

    [Fact]
    public void Client_DoesNotKeepTheSameLoopbackUriTwice()
    {
        var client = Client.Create("Test Client", ClientType.Public);

        client.AddRedirectUri("http://127.0.0.1:8080/callback");
        client.AddRedirectUri("http://127.0.0.1:9090/callback");
        client.AddRedirectUri(Registered);

        Assert.Equal("http://127.0.0.1:8080/callback", Assert.Single(client.RedirectUris).Value);
    }

    // 200 is the consent screen, 400 the error page, which never redirects.
    private async Task<HttpStatusCode> AuthorizeAsync(Guid clientId, string? redirectUri)
    {
        var session = await factory.CreateSessionAsync(await factory.CreateUserAsync());
        var parameters = AuthorizationCodeFlow.Parameters(clientId, redirectUri!, "openid");

        if (redirectUri is null)
        {
            parameters.Remove("redirect_uri");
        }

        using var response = await AuthorizationCodeFlow.GetAsync(_client, parameters, session);
        Assert.Null(response.Headers.Location);

        return response.StatusCode;
    }

    private async Task<Guid> CreateClientAsync(ClientType type, string redirectUri)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        var client = Client.Create("Test Client", type);
        client.AddRedirectUri(redirectUri);
        client.AllowScope(await context.Scopes.SingleAsync(scope => scope.Name == "openid", Cancellation));

        context.Clients.Add(client);
        await context.SaveChangesAsync(Cancellation);

        return client.Id;
    }

    private async Task<List<string>> GetRedirectUrisAsync(Guid clientId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var client = await context.Clients.AsNoTracking().SingleAsync(client => client.Id == clientId, Cancellation);

        return [.. client.RedirectUris.Select(redirectUri => redirectUri.Value)];
    }
}
