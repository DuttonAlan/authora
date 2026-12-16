// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using Authora.Api.Authentication;
using Authora.Core.Application.Authorization;
using Authora.Core.Domain.Enums;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks at request level who can call the admin API.
/// </summary>
public sealed class AdminApiAccessTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    // Any admin endpoint works, they all share the same policy.
    private const string Endpoint = "/api/users";

    // Returns only the own User, so everyone with the admin Scope can call it.
    private const string OwnUserEndpoint = "/api/me";

    private readonly HttpClient _client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false });

    [Fact]
    public async Task RequestWithoutCredentials_IsUnauthorized()
    {
        using var response = await _client.GetAsync(Endpoint, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer, DPoP algs=\"ES256 ES384 RS256 PS256\"", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task RequestWithOnlySessionCookie_IsUnauthorized()
    {
        // An administrator who is signed in through the browser, so the cookie alone must not be enough.
        var userId = await factory.CreateAdministratorAsync();
        var sessionToken = await factory.CreateSessionAsync(userId);

        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RequestWithUnknownToken_IsUnauthorized()
    {
        using var response = await SendAsync("not-a-token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer error=\"invalid_token\"", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task RequestWithExpiredToken_IsUnauthorized()
    {
        var userId = await factory.CreateAdministratorAsync();
        var token = await factory.IssueAccessTokenAsync(userId, [AdminApiScope.Name], DateTime.UtcNow.AddHours(-2));

        using var response = await SendAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Bearer error=\"invalid_token\"", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task RequestWithoutAdminScope_IsForbiddenWithInsufficientScope()
    {
        var userId = await factory.CreateAdministratorAsync();
        var token = await factory.IssueAccessTokenAsync(userId, ["openid"]);

        using var response = await SendAsync(token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(
            $"Bearer error=\"insufficient_scope\", scope=\"{AdminApiScope.Name}\"",
            response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task RequestWithoutAdminRole_IsForbidden()
    {
        var userId = await factory.CreateUserAsync();
        var token = await factory.IssueAccessTokenAsync(userId, [AdminApiScope.Name]);

        using var response = await SendAsync(token);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // A new token would not help, so the Client is not asked for another Scope.
        Assert.Empty(response.Headers.WwwAuthenticate);
    }

    [Theory]
    [InlineData(AdminRole.Viewer)]
    [InlineData(AdminRole.Administrator)]
    public async Task RequestWithAdminRole_Succeeds(AdminRole role)
    {
        var userId = await factory.CreateUserAsync(role);
        var token = await factory.IssueAccessTokenAsync(userId, [AdminApiScope.Name]);

        using var response = await SendAsync(token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task EveryEndpoint_RefusesAUserWithoutAdminRole()
    {
        var token = await factory.IssueAccessTokenAsync(await factory.CreateUserAsync(), [AdminApiScope.Name]);

        foreach (var (method, path) in GetAdminEndpoints())
        {
            Assert.Equal((method, path, HttpStatusCode.Forbidden), (method, path, await SendAsync(method, path, token)));
        }
    }

    [Fact]
    public async Task EveryChangingEndpoint_RefusesAViewer()
    {
        var token = await factory.IssueAccessTokenAsync(await factory.CreateUserAsync(AdminRole.Viewer), [AdminApiScope.Name]);
        var changing = GetAdminEndpoints().Where(endpoint => endpoint.Method != HttpMethod.Get).ToList();

        Assert.Contains((HttpMethod.Put, $"/api/users/{Guid.Empty}/role"), changing);
        Assert.Contains((HttpMethod.Delete, $"/api/users/{Guid.Empty}/role"), changing);

        foreach (var (method, path) in changing)
        {
            Assert.Equal((method, path, HttpStatusCode.Forbidden), (method, path, await SendAsync(method, path, token)));
        }
    }

    [Fact]
    public async Task EveryReadingEndpoint_IsOpenToAViewer()
    {
        var token = await factory.IssueAccessTokenAsync(await factory.CreateUserAsync(AdminRole.Viewer), [AdminApiScope.Name]);
        var reading = GetAdminEndpoints().Where(endpoint => endpoint.Method == HttpMethod.Get).ToList();

        Assert.NotEmpty(reading);

        // The Ids do not exist and parameters are missing, so some answer 404 or 400, but none refuses the caller.
        foreach (var (method, path) in reading)
        {
            var status = await SendAsync(method, path, token);

            Assert.True(
                status is HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
                $"{method} {path} answered {status}");
        }
    }

    [Fact]
    public async Task OwnUser_NeedsNoAdminRole()
    {
        var token = await factory.IssueAccessTokenAsync(await factory.CreateUserAsync(), [AdminApiScope.Name]);

        Assert.Equal(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, OwnUserEndpoint, token));
    }

    [Fact]
    public async Task RoleRemovedBetweenRequests_TakesEffectOnNextRequest()
    {
        var userId = await factory.CreateUserAsync(AdminRole.Viewer);
        var token = await factory.IssueAccessTokenAsync(userId, [AdminApiScope.Name]);

        using (var response = await SendAsync(token))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        await factory.SetRoleAsync(userId, role: null);

        using (var response = await SendAsync(token))
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    /// <summary>
    ///     Gets the admin endpoints that the running app serves, so a new one is tested without adding it here.
    /// </summary>
    private List<(HttpMethod Method, string Path)> GetAdminEndpoints()
    {
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("api/", StringComparison.Ordinal) == true)
            .SelectMany(endpoint => endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods
                .Select(method => (Method: new HttpMethod(method), Path: GetPath(endpoint))))
            .Where(endpoint => endpoint.Path != OwnUserEndpoint)
            .ToList();

        Assert.True(endpoints.Count > 50, $"Only {endpoints.Count} admin endpoints were found.");

        return [.. endpoints, (HttpMethod.Get, "/health/details")];
    }

    // Every route parameter is an Id, also where the route does not constrain it.
    private static string GetPath(RouteEndpoint endpoint)
    {
        return "/" + string.Join('/', endpoint.RoutePattern.PathSegments
            .Select(segment => string.Concat(segment.Parts.Select(part => part is RoutePatternLiteralPart literal
                ? literal.Content
                : Guid.Empty.ToString()))));
    }

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, string accessToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (method == HttpMethod.Post || method == HttpMethod.Put)
        {
            request.Content = JsonContent.Create(new { });
        }

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    private async Task<HttpResponseMessage> SendAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
