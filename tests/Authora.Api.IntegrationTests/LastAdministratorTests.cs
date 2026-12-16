// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;

using Authora.Core.Application.Authorization;
using Authora.Core.Domain.Enums;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the last administrator cannot be removed, also not by concurrent requests.
/// </summary>
/// <remarks>
///     Uses its own database, so no other test creates administrators that would be counted.
/// </remarks>
public sealed class LastAdministratorTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const int Attempts = 10;

    private readonly HttpClient _client = factory.CreateClient();

    /// <summary>
    ///     The requests that end the rights of an administrator: the method, the path below the User and the body.
    /// </summary>
    public static TheoryData<string, string, string?> RemovingRequests() => new()
    {
        { "DELETE", "/role", null },
        { "PUT", "/role", """{ "role": "Viewer" }""" },
        { "POST", "/deactivate", null },
        { "DELETE", "", null }
    };

    [Theory]
    [MemberData(nameof(RemovingRequests))]
    public async Task LastAdministrator_CannotBeRemoved(string method, string path, string? body)
    {
        var last = await factory.CreateAdministratorAsync();
        var token = await factory.IssueAccessTokenAsync(last, [AdminApiScope.Name]);

        // Neither counts: a Viewer, and an administrator who cannot sign in.
        await factory.CreateUserAsync(AdminRole.Viewer);
        var deactivated = await factory.CreateAdministratorAsync();

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(HttpMethod.Post, $"/api/users/{deactivated}/deactivate", token));

        Assert.Equal(HttpStatusCode.Conflict, await SendAsync(new HttpMethod(method), $"/api/users/{last}{path}", token, body));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(HttpMethod.Get, "/api/users", token));

        // With another administrator, it works.
        var other = await factory.CreateAdministratorAsync();

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(new HttpMethod(method), $"/api/users/{last}{path}", token, body));

        await factory.SetRoleAsync(last, role: null);
        await factory.SetRoleAsync(other, role: null);
    }

    [Theory]
    [MemberData(nameof(RemovingRequests))]
    public async Task LastTwoAdministrators_RemovedAtTheSameTime_KeepOne(string method, string path, string? body)
    {
        // Repeated, because a single run can pass by chance even without the lock.
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var first = await factory.CreateAdministratorAsync();
            var second = await factory.CreateAdministratorAsync();
            var firstToken = await factory.IssueAccessTokenAsync(first, [AdminApiScope.Name]);
            var secondToken = await factory.IssueAccessTokenAsync(second, [AdminApiScope.Name]);

            // Each removes themselves, so neither request is refused because its caller lost the role.
            var statuses = await Task.WhenAll(
                SendAsync(new HttpMethod(method), $"/api/users/{first}{path}", firstToken, body),
                SendAsync(new HttpMethod(method), $"/api/users/{second}{path}", secondToken, body));

            Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Conflict], statuses.Order());

            // Leaves no administrator, so the next attempt starts with exactly two again.
            await factory.SetRoleAsync(first, role: null);
            await factory.SetRoleAsync(second, role: null);
        }
    }

    private async Task<HttpStatusCode> SendAsync(HttpMethod method, string path, string accessToken, string? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (body is not null)
        {
            request.Content = new StringContent(body, MediaTypeHeaderValue.Parse("application/json"));
        }

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }
}
