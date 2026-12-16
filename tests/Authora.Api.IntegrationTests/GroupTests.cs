// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

using Authora.Core.Application.Authorization;
using Authora.Core.Application.Groups.Create;
using Authora.Core.Application.Groups.GetMembers;
using Authora.Core.Application.Paging;
using Authora.Core.Application.Users;
using Authora.Core.Domain.Enums;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that Users are added to Groups and removed again.
/// </summary>
public sealed class GroupTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task DeleteGroup_EndsMemberships_AndKeepsTheUsers()
    {
        var adminToken = await IssueAdministratorTokenAsync();
        var memberId = await factory.CreateUserAsync();
        var groupId = await CreateGroupAsync(adminToken);

        await AssertStatusAsync(HttpStatusCode.NoContent, HttpMethod.Put, $"/api/groups/{groupId}/members/{memberId}", adminToken);
        await AssertStatusAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"/api/groups/{groupId}", adminToken);

        var groups = await GetAsync<List<UserGroupResponse>>($"/api/users/{memberId}/groups", adminToken);
        Assert.Empty(groups);

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        Assert.True(await context.Users.AnyAsync(user => user.Id == memberId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddMemberTwice_KeepsOneMembership()
    {
        var adminToken = await IssueAdministratorTokenAsync();
        var memberId = await factory.CreateUserAsync();
        var groupId = await CreateGroupAsync(adminToken);

        await AssertStatusAsync(HttpStatusCode.NoContent, HttpMethod.Put, $"/api/groups/{groupId}/members/{memberId}", adminToken);
        await AssertStatusAsync(HttpStatusCode.NoContent, HttpMethod.Put, $"/api/groups/{groupId}/members/{memberId}", adminToken);

        var members = await GetAsync<PagedResponse<GetGroupMembersResponse>>($"/api/groups/{groupId}/members", adminToken);

        Assert.Equal(1, members.Total);
        Assert.Equal(memberId, Assert.Single(members.Items).Id);
    }

    [Fact]
    public async Task ConcurrentIdenticalAssignments_AllSucceed()
    {
        const int Requests = 8;

        var adminToken = await IssueAdministratorTokenAsync();
        var memberId = await factory.CreateUserAsync();
        var groupId = await CreateGroupAsync(adminToken);

        await AssertAllStatusAsync(HttpStatusCode.NoContent, Requests, HttpMethod.Put, $"/api/groups/{groupId}/members/{memberId}", adminToken);

        Assert.Equal(groupId, Assert.Single(await GetAsync<List<UserGroupResponse>>($"/api/users/{memberId}/groups", adminToken)).Id);

        await AssertAllStatusAsync(HttpStatusCode.NoContent, Requests, HttpMethod.Delete, $"/api/groups/{groupId}/members/{memberId}", adminToken);

        Assert.Empty(await GetAsync<List<UserGroupResponse>>($"/api/users/{memberId}/groups", adminToken));
    }

    [Fact]
    public async Task CreateGroupWithPaddedName_IsBadRequest()
    {
        var adminToken = await IssueAdministratorTokenAsync();

        using var response = await SendAsync(
            HttpMethod.Post,
            "/api/groups",
            adminToken,
            new { Name = $" group-{Guid.NewGuid():N} ", DisplayName = "Padded" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AddUnknownUserOrToUnknownGroup_IsNotFound()
    {
        var adminToken = await IssueAdministratorTokenAsync();
        var memberId = await factory.CreateUserAsync();
        var groupId = await CreateGroupAsync(adminToken);

        await AssertStatusAsync(HttpStatusCode.NotFound, HttpMethod.Put, $"/api/groups/{groupId}/members/{Guid.NewGuid()}", adminToken);
        await AssertStatusAsync(HttpStatusCode.NotFound, HttpMethod.Put, $"/api/groups/{Guid.NewGuid()}/members/{memberId}", adminToken);
    }

    [Fact]
    public async Task CreateGroupWithUsedName_IsConflict()
    {
        var adminToken = await IssueAdministratorTokenAsync();
        var name = $"group-{Guid.NewGuid():N}";

        await CreateGroupAsync(adminToken, name);

        using var response = await SendAsync(HttpMethod.Post, "/api/groups", adminToken, new { Name = name, DisplayName = "Again" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task ManageMembers_AsViewer_IsForbidden()
    {
        var adminToken = await IssueAdministratorTokenAsync();
        var groupId = await CreateGroupAsync(adminToken);

        var callerId = await factory.CreateUserAsync(AdminRole.Viewer);
        var callerToken = await factory.IssueAccessTokenAsync(callerId, [AdminApiScope.Name]);

        await AssertStatusAsync(HttpStatusCode.OK, HttpMethod.Get, $"/api/groups/{groupId}", callerToken);
        await AssertStatusAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"/api/groups/{groupId}/members/{callerId}", callerToken);
    }

    private async Task<string> IssueAdministratorTokenAsync()
    {
        var administratorId = await factory.CreateAdministratorAsync();

        return await factory.IssueAccessTokenAsync(administratorId, [AdminApiScope.Name]);
    }

    private async Task<Guid> CreateGroupAsync(string accessToken, string? name = null)
    {
        using var response = await SendAsync(
            HttpMethod.Post,
            "/api/groups",
            accessToken,
            new { Name = name ?? $"group-{Guid.NewGuid():N}", DisplayName = "Test Group" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<CreateGroupResponse>(TestContext.Current.CancellationToken);

        return created!.Id;
    }

    private async Task<T> GetAsync<T>(string uri, string accessToken)
    {
        using var response = await SendAsync(HttpMethod.Get, uri, accessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, TestContext.Current.CancellationToken))!;
    }

    private async Task AssertStatusAsync(HttpStatusCode expected, HttpMethod method, string uri, string accessToken)
    {
        using var response = await SendAsync(method, uri, accessToken);

        Assert.Equal(expected, response.StatusCode);
    }

    private async Task AssertAllStatusAsync(HttpStatusCode expected, int count, HttpMethod method, string uri, string accessToken)
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, count).Select(_ => SendAsync(method, uri, accessToken)));

        try
        {
            Assert.All(responses, response => Assert.Equal(expected, response.StatusCode));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, string accessToken, object? body = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
