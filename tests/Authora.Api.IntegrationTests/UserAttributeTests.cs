// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Authora.Api.Authentication;
using Authora.Api.Pages.Account;
using Authora.Core.Abstractions;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Core.Domain.Exceptions;
using Authora.Infrastructure.Persistence;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks custom User attributes: their definitions in the admin API, the validation of values per type, values
///     set by administrators and by Users on their account page, and their release as claims through Scopes in ID
///     Tokens, at UserInfo, in JWT Access Tokens and at introspection.
/// </summary>
public sealed class UserAttributeTests(AuthoraApiFactory factory) : IClassFixture<AuthoraApiFactory>
{
    private const string Secret = "user-attribute-test-secret-0123456789";

    private readonly HttpClient _client = factory.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    [Fact]
    public async Task Definitions_CanBeCreatedChangedAndDeleted_AndAreAudited()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("employee_number");

        using var created = await SendAsync(HttpMethod.Post, "/api/user-attributes", adminToken, new
        {
            name,
            displayName = "Employee number",
            type = "String",
            description = "Your number in the HR system.",
            pattern = @"[A-Z]{2}-\d{4}",
            maxLength = 7
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        Assert.EndsWith($"/api/user-attributes/{id}", created.Headers.Location!.OriginalString, StringComparison.Ordinal);

        var attribute = await GetJsonAsync($"/api/user-attributes/{id}", adminToken);
        Assert.Equal(name, attribute.GetProperty("name").GetString());
        Assert.Equal("String", attribute.GetProperty("type").GetString());
        Assert.Equal(@"[A-Z]{2}-\d{4}", attribute.GetProperty("pattern").GetString());
        Assert.Equal(7, attribute.GetProperty("maxLength").GetInt32());
        Assert.False(attribute.GetProperty("isUserEditable").GetBoolean());
        Assert.Empty(attribute.GetProperty("scopes").EnumerateArray());

        using (var updated = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{id}", adminToken, new
        {
            displayName = "Staff number",
            description = "",
            pattern = "",
            maxLength = 0,
            isUserEditable = true
        }))
        {
            Assert.Equal(HttpStatusCode.NoContent, updated.StatusCode);
        }

        attribute = await GetJsonAsync($"/api/user-attributes/{id}", adminToken);
        Assert.Equal("Staff number", attribute.GetProperty("displayName").GetString());
        Assert.Equal(JsonValueKind.Null, attribute.GetProperty("description").ValueKind);
        Assert.Equal(JsonValueKind.Null, attribute.GetProperty("pattern").ValueKind);
        Assert.Equal(JsonValueKind.Null, attribute.GetProperty("maxLength").ValueKind);
        Assert.True(attribute.GetProperty("isUserEditable").GetBoolean());

        var all = await GetJsonAsync("/api/user-attributes", adminToken);
        Assert.Contains(all.EnumerateArray(), entry => entry.GetProperty("id").GetGuid() == id);

        using (var deleted = await SendAsync(HttpMethod.Delete, $"/api/user-attributes/{id}", adminToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        using (var missing = await SendAsync(HttpMethod.Get, $"/api/user-attributes/{id}", adminToken))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        // Idempotent, like deleting other objects.
        using (var again = await SendAsync(HttpMethod.Delete, $"/api/user-attributes/{id}", adminToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        }

        var events = await GetEventsAsync(id.ToString());
        Assert.Equal(
            [AuditEventTypes.UserAttributes.Created, AuditEventTypes.UserAttributes.Updated, AuditEventTypes.UserAttributes.Deleted],
            events.Select(auditEvent => auditEvent.Type));
        Assert.All(events, auditEvent => Assert.Equal(AuditTargetTypes.UserAttribute, auditEvent.TargetType));
        Assert.Contains("type String", events[0].Details, StringComparison.Ordinal);
        Assert.Contains("removed from 0 User(s)", events[2].Details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sub")]
    [InlineData("email")]
    [InlineData("Email")]
    [InlineData("phone_number")]
    [InlineData("roles")]
    [InlineData("groups")]
    [InlineData("client_id")]
    [InlineData("nonce")]
    [InlineData("role")]
    [InlineData("Role")]
    [InlineData("group")]
    [InlineData("permission")]
    [InlineData("permissions")]
    [InlineData("scp")]
    [InlineData("scopes")]
    [InlineData("is_admin")]
    [InlineData("nameid")]
    [InlineData("unique_name")]
    [InlineData("upn")]
    [InlineData("oid")]
    [InlineData("tid")]
    [InlineData("http://schemas.microsoft.com/ws/2008/06/identity/claims/role")]
    [InlineData("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name")]
    public async Task Create_WithReservedClaimName_IsRejected(string name)
    {
        var adminToken = await GetAdminTokenAsync();

        using var response = await SendAsync(HttpMethod.Post, "/api/user-attributes", adminToken, new { name, displayName = "Reserved", type = "String" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("with space", "String", null, null)]
    [InlineData("quote\"d", "String", null, null)]
    [InlineData("valid_name", "Number", "[0-9]+", null)]
    [InlineData("valid_name", "Boolean", null, 10)]
    [InlineData("valid_name", "String", "([a-z", null)]
    [InlineData("valid_name", "String", null, 1001)]
    [InlineData("valid_name", "Unknown", null, null)]
    public async Task Create_WithInvalidDefinition_IsRejected(string name, string type, string? pattern, int? maxLength)
    {
        var adminToken = await GetAdminTokenAsync();

        using var response = await SendAsync(HttpMethod.Post, "/api/user-attributes", adminToken, new
        {
            name = name == "valid_name" ? UniqueName("valid") : name,
            displayName = "Invalid",
            type,
            pattern,
            maxLength
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithTakenName_IsConflict()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("department");

        await CreateAttributeAsync(adminToken, name, "String");

        using var response = await SendAsync(HttpMethod.Post, "/api/user-attributes", adminToken, new { name, displayName = "Again", type = "Number" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("String", "\"  Sales  \"", "\"Sales\"")]
    [InlineData("Number", "42.50", "42.50")]
    [InlineData("Number", "-7", "-7")]
    [InlineData("Boolean", "true", "true")]
    [InlineData("Date", "\"1990-02-28\"", "\"1990-02-28\"")]
    [InlineData("StringList", "[\" a \", \"\", \"b\"]", "[\"a\",\"b\"]")]
    public async Task SetValue_OfEachType_IsNormalizedAndReturned(string type, string value, string expected)
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("value");
        await CreateAttributeAsync(adminToken, name, type);
        var userId = await factory.CreateUserAsync();

        using (var response = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": {value}}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        var user = await GetJsonAsync($"/api/users/{userId}", adminToken);
        Assert.Equal(expected, user.GetProperty("attributes").GetProperty(name).GetRawText().Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("String", "42")]
    [InlineData("String", "\"tab\\there\"")]
    [InlineData("String", "\"half an emoji \\ud83d\"")]
    [InlineData("Date", "\"\\ud800\"")]
    [InlineData("StringList", "[\"valid\", \"\\ud800\"]")]
    [InlineData("Number", "\"42\"")]
    [InlineData("Boolean", "\"yes\"")]
    [InlineData("Date", "\"28.02.1990\"")]
    [InlineData("Date", "\"1990-02-30\"")]
    [InlineData("StringList", "\"not a list\"")]
    [InlineData("StringList", "[1, 2]")]
    public async Task SetValue_OfWrongType_IsRejected(string type, string value)
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("invalid");
        await CreateAttributeAsync(adminToken, name, type);
        var userId = await factory.CreateUserAsync();

        using var response = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": {value}}}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty((await GetUserAsync(userId)).Attributes);
    }

    [Fact]
    public async Task SetValue_IsCheckedAgainstPatternAndMaxLength()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("code");
        await CreateAttributeAsync(adminToken, name, "StringList", pattern: @"[A-Z]{2}-\d+", maxLength: 7);
        var userId = await factory.CreateUserAsync();

        // The pattern must match the whole value, not only a part.
        foreach (var invalid in new[] { "[\"xAB-1\"]", "[\"AB-1x\"]", "[\"AB-12345\"]", "[\"AB-1\", \"ab-2\"]" })
        {
            using var rejected = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": {invalid}}}");
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        using (var accepted = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": [\"AB-1\", \"CD-2345\"]}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        }

        Assert.Equal(["AB-1", "CD-2345"], (await GetUserAsync(userId)).Attributes[name].EnumerateArray().Select(entry => entry.GetString()));
    }

    [Fact]
    public void List_IsLimitedInEntriesAndLength_BeforeItIsMatched()
    {
        // Fails for every entry, so the other messages show that the limits are checked first.
        var attribute = UserAttribute.Create("codes", "Codes", UserAttributeType.StringList);
        attribute.SetPattern("never");

        var tooMany = JsonSerializer.SerializeToElement(Enumerable.Repeat("a", UserAttribute.MaxListEntries + 1));
        Assert.Contains("more than 100 entries", Assert.Throws<DomainValidationException>(() => attribute.Normalize(tooMany)).Message, StringComparison.Ordinal);

        var tooLong = JsonSerializer.SerializeToElement(Enumerable.Repeat(new string('a', 1000), 11));
        Assert.Contains("10000 characters in total", Assert.Throws<DomainValidationException>(() => attribute.Normalize(tooLong)).Message, StringComparison.Ordinal);

        attribute.SetPattern(null);
        Assert.Equal(10, attribute.Normalize(JsonSerializer.SerializeToElement(Enumerable.Repeat(new string('a', 1000), 10)))!.Value.GetArrayLength());
    }

    [Fact]
    public void List_HasOneTimeBudgetForItsPattern()
    {
        // Every entry matches in the end, after the first alternative tried an exponential number of ways.
        var attribute = UserAttribute.Create("codes", "Codes", UserAttributeType.StringList);
        attribute.SetPattern("(?:a|aa)+b|a+");

        var list = JsonSerializer.SerializeToElement(Enumerable.Repeat(new string('a', 28), UserAttribute.MaxListEntries));

        Assert.Contains("could not be checked", Assert.Throws<DomainValidationException>(() => attribute.Normalize(list)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetOwnValue_WithoutBeingAdministrator_IsDenied_UnlessUsersMayEditTheAttribute()
    {
        var adminToken = await GetAdminTokenAsync();
        var limit = UniqueName("approval_limit");
        var nickname = UniqueName("nickname");
        await CreateAttributeAsync(adminToken, limit, "Number");
        await CreateAttributeAsync(adminToken, nickname, "String", isUserEditable: true);

        var helpdeskId = await factory.CreateUserAsync(PermissionNames.Users.Update);
        var helpdeskToken = await factory.IssueAccessTokenAsync(helpdeskId, [AdminApiScope.Name]);

        using (var denied = await SetAttributesAsync(helpdeskToken, helpdeskId, $"{{\"{limit}\": 100000, \"{nickname}\": \"Ada\"}}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        }

        Assert.Empty((await GetUserAsync(helpdeskId)).Attributes);

        var failed = Assert.Single(await GetEventsAsync(helpdeskId.ToString(), AuditEventTypes.Users.Updated));
        Assert.Equal(AuditOutcome.Failed, failed.Outcome);
        Assert.Equal(helpdeskId, failed.ActorUserId);
        Assert.Contains(limit, failed.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("100000", failed.Details, StringComparison.Ordinal);

        using (var editable = await SetAttributesAsync(helpdeskToken, helpdeskId, $"{{\"{nickname}\": \"Ada\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, editable.StatusCode);
        }

        // Someone else sets it, and a form that sends it back unchanged is fine.
        using (var byAdmin = await SetAttributesAsync(adminToken, helpdeskId, $"{{\"{limit}\": 100}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, byAdmin.StatusCode);
        }

        using (var unchanged = await SetAttributesAsync(helpdeskToken, helpdeskId, $"{{\"{limit}\": 100, \"{nickname}\": \"Grace\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, unchanged.StatusCode);
        }

        using (var removed = await SetAttributesAsync(helpdeskToken, helpdeskId, $"{{\"{limit}\": null}}"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, removed.StatusCode);
        }

        // For others it stays part of the Permission, and administrators may set their own.
        using (var other = await SetAttributesAsync(helpdeskToken, await factory.CreateUserAsync(), $"{{\"{limit}\": 5}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, other.StatusCode);
        }

        var administratorId = await factory.CreateAdministratorAsync();
        using var own = await SetAttributesAsync(await factory.IssueAccessTokenAsync(administratorId, [AdminApiScope.Name]), administratorId, $"{{\"{limit}\": 5}}");
        Assert.Equal(HttpStatusCode.NoContent, own.StatusCode);
    }

    [Fact]
    public async Task ClearValues_RemovesTheValueFromEveryUser_OnceUsersMayNoLongerEditIt()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("title");
        var other = UniqueName("other");
        var id = await CreateAttributeAsync(adminToken, name, "String", isUserEditable: true);
        await CreateAttributeAsync(adminToken, other, "String");
        var userIds = new[] { await factory.CreateUserAsync(), await factory.CreateUserAsync() };

        foreach (var userId in userIds)
        {
            using var set = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": \"Boss\", \"{other}\": \"kept\"}}");
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        Assert.Equal(2, (await GetJsonAsync($"/api/user-attributes/{id}", adminToken)).GetProperty("userCount").GetInt32());

        // While Users may edit it, they could enter it again right away.
        using (var refused = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{id}", adminToken, new { clearValues = true }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        using (var cleared = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{id}", adminToken, new { isUserEditable = false, clearValues = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        }

        Assert.Equal(0, (await GetJsonAsync($"/api/user-attributes/{id}", adminToken)).GetProperty("userCount").GetInt32());

        foreach (var userId in userIds)
        {
            var attributes = (await GetUserAsync(userId)).Attributes;
            Assert.False(attributes.ContainsKey(name));
            Assert.Equal("kept", attributes[other].GetString());
        }

        var updated = Assert.Single(await GetEventsAsync(id.ToString(), AuditEventTypes.UserAttributes.Updated));
        Assert.Contains("value removed from 2 User(s)", updated.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClearValues_AfterEditingWasTurnedOffEarlier_RemovesTheValue()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("title");
        var id = await CreateAttributeAsync(adminToken, name, "String", isUserEditable: true);
        var userId = await factory.CreateUserAsync();

        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": \"Boss\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        using (var turnedOff = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{id}", adminToken, new { isUserEditable = false }))
        {
            Assert.Equal(HttpStatusCode.NoContent, turnedOff.StatusCode);
        }

        // The value stays and is still counted, so the admin interface can offer to remove it.
        var attribute = await GetJsonAsync($"/api/user-attributes/{id}", adminToken);
        Assert.False(attribute.GetProperty("isUserEditable").GetBoolean());
        Assert.Equal(1, attribute.GetProperty("userCount").GetInt32());

        using (var cleared = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{id}", adminToken, new { isUserEditable = false, clearValues = true }))
        {
            Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        }

        Assert.False((await GetUserAsync(userId)).Attributes.ContainsKey(name));
    }

    [Fact]
    public async Task SetValues_OfUnknownAttribute_IsRejected_AndNullRemovesAValue()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("team");
        await CreateAttributeAsync(adminToken, name, "String");
        var userId = await factory.CreateUserAsync();

        using (var unknown = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": \"Blue\", \"{UniqueName("unknown")}\": \"x\"}}"))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        }

        // Nothing of the rejected request was saved.
        Assert.Empty((await GetUserAsync(userId)).Attributes);

        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": \"Blue\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        using (var removed = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": null}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        }

        Assert.Empty((await GetUserAsync(userId)).Attributes);
    }

    [Fact]
    public async Task UserUpdated_ListsChangedAttributeNames_ButNoValues()
    {
        var adminToken = await GetAdminTokenAsync();
        var department = UniqueName("department");
        var costCenter = UniqueName("cost_center");
        await CreateAttributeAsync(adminToken, department, "String");
        await CreateAttributeAsync(adminToken, costCenter, "Number");
        var userId = await factory.CreateUserAsync();

        using (var first = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Secret department\", \"{costCenter}\": 4711}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        }

        // An unchanged value is not listed.
        using (var second = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Secret department\", \"{costCenter}\": 4712}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        }

        var events = await GetEventsAsync(userId.ToString(), AuditEventTypes.Users.Updated);
        Assert.Equal(2, events.Count);
        Assert.Equal($"Attributes: {string.Join(", ", new[] { department, costCenter }.Order(StringComparer.Ordinal))}", events[0].Details);
        Assert.Equal($"Attributes: {costCenter}", events[1].Details);
        Assert.All(events, auditEvent =>
        {
            Assert.DoesNotContain("Secret", auditEvent.Details, StringComparison.Ordinal);
            Assert.DoesNotContain("4711", auditEvent.Details, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task DeletingADefinition_RemovesItsValuesAndRelease()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("badge");
        var id = await CreateAttributeAsync(adminToken, name, "String");
        var other = UniqueName("other");
        await CreateAttributeAsync(adminToken, other, "String");
        var (scopeName, scopeId) = await CreateScopeAsync(adminToken, name);
        var userId = await factory.CreateUserAsync();

        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": \"B-1\", \"{other}\": \"kept\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        Assert.Equal([scopeName], (await GetJsonAsync($"/api/user-attributes/{id}", adminToken)).GetProperty("scopes").EnumerateArray().Select(scope => scope.GetString()));

        using (var deleted = await SendAsync(HttpMethod.Delete, $"/api/user-attributes/{id}", adminToken))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        var attributes = (await GetUserAsync(userId)).Attributes;
        Assert.False(attributes.ContainsKey(name));
        Assert.Equal("kept", attributes[other].GetString());
        Assert.Empty((await GetJsonAsync($"/api/scopes/{scopeId}", adminToken)).GetProperty("releasedAttributes").EnumerateArray());

        var deletedEvent = Assert.Single(await GetEventsAsync(id.ToString(), AuditEventTypes.UserAttributes.Deleted));
        Assert.Equal($"Name '{name}', removed from 1 User(s), no longer released by '{scopeName}'", deletedEvent.Details);

        // A new attribute with the same Name starts without values.
        await CreateAttributeAsync(adminToken, name, "Number");
        Assert.False((await GetUserAsync(userId)).Attributes.ContainsKey(name));
    }

    [Fact]
    public async Task Scope_WithUnknownReleasedAttribute_IsRejected()
    {
        var adminToken = await GetAdminTokenAsync();

        using var response = await SendAsync(HttpMethod.Post, "/api/scopes", adminToken, new
        {
            name = UniqueName("scope"),
            displayName = "Scope",
            releasedAttributes = new[] { UniqueName("missing") }
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task IdTokenAndUserInfo_ContainOnlyAttributesOfTheGrantedScopes()
    {
        var adminToken = await GetAdminTokenAsync();
        var department = UniqueName("department");
        var startDate = UniqueName("start_date");
        var unset = UniqueName("unset");
        await CreateAttributeAsync(adminToken, department, "String");
        await CreateAttributeAsync(adminToken, startDate, "Date");
        await CreateAttributeAsync(adminToken, unset, "Boolean");
        var (hr, _) = await CreateScopeAsync(adminToken, department, unset);
        var (payroll, _) = await CreateScopeAsync(adminToken, startDate);

        var userId = await factory.CreateUserAsync();
        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Sales\", \"{startDate}\": \"2020-01-15\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        var (clientId, redirectUri) = await CreateFirstPartyClientAsync("openid", hr, payroll);
        var session = await factory.CreateSessionAsync(userId);

        var tokens = await AuthorizationCodeFlow.ExchangeAsync(_client, clientId, redirectUri, await GetCodeAsync(clientId, redirectUri, $"openid {hr}", [], session));
        var (_, claims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, tokens.GetProperty("id_token").GetString()!);

        Assert.Equal("Sales", claims.GetProperty(department).GetString());
        Assert.False(claims.TryGetProperty(startDate, out _));

        // A released attribute without value is left out, not null.
        Assert.False(claims.TryGetProperty(unset, out _));

        var userInfo = await GetUserInfoAsync(tokens.GetProperty("access_token").GetString()!);
        Assert.Equal("Sales", userInfo.GetProperty(department).GetString());
        Assert.False(userInfo.TryGetProperty(startDate, out _));

        // Without the Scope, no attribute at all.
        var openIdOnly = await AuthorizationCodeFlow.ExchangeAsync(_client, clientId, redirectUri, await GetCodeAsync(clientId, redirectUri, "openid", [], session));
        var (_, openIdClaims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, openIdOnly.GetProperty("id_token").GetString()!);
        Assert.False(openIdClaims.TryGetProperty(department, out _));
        Assert.False((await GetUserInfoAsync(openIdOnly.GetProperty("access_token").GetString()!)).TryGetProperty(department, out _));

        // A change of the value and of the release shows at UserInfo right away.
        using (var changed = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Marketing\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        }

        Assert.Equal("Marketing", (await GetUserInfoAsync(tokens.GetProperty("access_token").GetString()!)).GetProperty(department).GetString());
    }

    [Fact]
    public async Task JwtAccessToken_AndIntrospection_ContainAttributesOfTheScopesTheApiServes()
    {
        var adminToken = await GetAdminTokenAsync();
        var level = UniqueName("level");
        var department = UniqueName("department");
        await CreateAttributeAsync(adminToken, level, "Number");
        await CreateAttributeAsync(adminToken, department, "String");
        var (read, _) = await CreateScopeAsync(adminToken, level);
        var (jwtApi, jwtApiId) = await CreateApiAsync(read, AccessTokenFormat.Jwt);
        var (opaqueApi, opaqueApiId) = await CreateApiAsync(read, AccessTokenFormat.Opaque);

        // A System Scope can release attributes too; no API serves it, so they stay out of Access Tokens for APIs.
        var profile = (await GetJsonAsync("/api/scopes", adminToken)).EnumerateArray().Single(scope => scope.GetProperty("name").GetString() == "profile");
        using (var released = await SendAsync(HttpMethod.Put, $"/api/scopes/{profile.GetProperty("id").GetGuid()}", adminToken, new { releasedAttributes = new[] { department } }))
        {
            Assert.Equal(HttpStatusCode.NoContent, released.StatusCode);
        }

        var userId = await factory.CreateUserAsync();
        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{level}\": 3, \"{department}\": \"Sales\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        var (clientId, redirectUri) = await CreateFirstPartyClientAsync("openid", "profile", read);
        var session = await factory.CreateSessionAsync(userId);

        var jwtTokens = await AuthorizationCodeFlow.ExchangeAsync(
            _client, clientId, redirectUri, await GetCodeAsync(clientId, redirectUri, $"openid profile {read}", [jwtApi], session));
        var jwt = jwtTokens.GetProperty("access_token").GetString()!;
        var (_, claims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, jwt);

        // Only the attributes of the Scopes the API serves.
        Assert.Equal(3, claims.GetProperty(level).GetInt32());
        Assert.False(claims.TryGetProperty(department, out _));

        // The ID Token has the attributes of all granted Scopes.
        var (_, idClaims) = await AuthorizationCodeFlow.VerifyIdTokenAsync(_client, jwtTokens.GetProperty("id_token").GetString()!);
        Assert.Equal(3, idClaims.GetProperty(level).GetInt32());
        Assert.Equal("Sales", idClaims.GetProperty(department).GetString());

        // An opaque token for an API gets them live at introspection, only for the API in its audience.
        var opaqueTokens = await AuthorizationCodeFlow.ExchangeAsync(
            _client, clientId, redirectUri, await GetCodeAsync(clientId, redirectUri, $"openid profile {read}", [opaqueApi], session));
        var opaque = opaqueTokens.GetProperty("access_token").GetString()!;

        var introspection = await IntrospectAsync(opaqueApiId, opaque);
        Assert.True(introspection.GetProperty("active").GetBoolean());
        Assert.Equal(3, introspection.GetProperty(level).GetInt32());
        Assert.False(introspection.TryGetProperty(department, out _));

        Assert.False((await IntrospectAsync(jwtApiId, opaque)).GetProperty("active").GetBoolean());

        // A Scope that no longer releases an attribute stops releasing it at once.
        var readId = (await GetJsonAsync("/api/scopes", adminToken)).EnumerateArray().Single(scope => scope.GetProperty("name").GetString() == read).GetProperty("id").GetGuid();
        using (var stopped = await SendAsync(HttpMethod.Put, $"/api/scopes/{readId}", adminToken, new { releasedAttributes = Array.Empty<string>() }))
        {
            Assert.Equal(HttpStatusCode.NoContent, stopped.StatusCode);
        }

        Assert.False((await IntrospectAsync(opaqueApiId, opaque)).TryGetProperty(level, out _));
    }

    [Fact]
    public async Task Introspection_OfTheApisOwnToken_ContainsOnlyAttributesOfTheScopesItServes()
    {
        var adminToken = await GetAdminTokenAsync();
        var level = UniqueName("level");
        var department = UniqueName("department");
        await CreateAttributeAsync(adminToken, level, "Number");
        await CreateAttributeAsync(adminToken, department, "String");
        var (read, _) = await CreateScopeAsync(adminToken, level);
        var (_, profileReleases) = await CreateScopeAsync(adminToken, department);
        var (_, apiId) = await CreateApiAsync(read, AccessTokenFormat.Opaque);

        var userId = await factory.CreateUserAsync();
        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{level}\": 3, \"{department}\": \"Sales\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        // A third-party Client needs the User's approval, see AttributeConsentTests.
        await SetFirstPartyAsync(apiId);

        // The API requested a token for itself with a Scope it does not serve: it sees that Scope, but not its attributes.
        var otherScope = (await GetJsonAsync($"/api/scopes/{profileReleases}", adminToken)).GetProperty("name").GetString()!;
        var token = await factory.IssueAccessTokenAsync(userId, [read, otherScope], clientId: apiId);

        var introspection = await IntrospectAsync(apiId, token);
        Assert.True(introspection.GetProperty("active").GetBoolean());
        Assert.Contains(otherScope, introspection.GetProperty("scope").GetString()!.Split(' '));
        Assert.Equal(3, introspection.GetProperty(level).GetInt32());
        Assert.False(introspection.TryGetProperty(department, out _));
    }

    [Fact]
    public async Task UnchangedValue_IsNotCheckedAgainstNewerRules()
    {
        var adminToken = await GetAdminTokenAsync();
        var department = UniqueName("department");
        var team = UniqueName("team");
        var departmentId = await CreateAttributeAsync(adminToken, department, "String", isUserEditable: true, displayName: "Department");
        await CreateAttributeAsync(adminToken, team, "String", isUserEditable: true, displayName: "Team");

        var (userId, _) = await factory.CreateUserWithPasswordAsync("correct-horse-battery-staple");
        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Research and Development\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        using (var tightened = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{departmentId}", adminToken, new { maxLength = 5 }))
        {
            Assert.Equal(HttpStatusCode.NoContent, tightened.StatusCode);
        }

        // A form sends all values back: the old one is kept, the other one saved.
        using (var admin = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Research and Development\", \"{team}\": \"Blue\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, admin.StatusCode);
        }

        var session = await factory.CreateSessionAsync(userId);
        var (status, html) = await PostAttributesAsync(session, [(department, "Research and Development"), (team, "Green")]);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(AccountModel.AttributesSavedMessage, html, StringComparison.Ordinal);

        var attributes = (await GetUserAsync(userId)).Attributes;
        Assert.Equal("Research and Development", attributes[department].GetString());
        Assert.Equal("Green", attributes[team].GetString());

        // A changed value must fit the new rules.
        using var changed = await SetAttributesAsync(adminToken, userId, $"{{\"{department}\": \"Research\"}}");
        Assert.Equal(HttpStatusCode.BadRequest, changed.StatusCode);
    }

    [Fact]
    public async Task AccountPage_AcceptsNumbersWithExponent()
    {
        var adminToken = await GetAdminTokenAsync();
        var height = UniqueName("height");
        await CreateAttributeAsync(adminToken, height, "Number", isUserEditable: true, displayName: "Height");

        var (userId, _) = await factory.CreateUserWithPasswordAsync("correct-horse-battery-staple");
        var session = await factory.CreateSessionAsync(userId);

        var (status, html) = await PostAttributesAsync(session, [(height, "1.8e2")]);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(AccountModel.AttributesSavedMessage, html, StringComparison.Ordinal);
        Assert.Equal(180m, (await GetUserAsync(userId)).Attributes[height].GetDecimal());
    }

    [Fact]
    public async Task AccountPage_SetsEditableAttributes_AndRejectsAdminOnlyOnes()
    {
        var adminToken = await GetAdminTokenAsync();
        var nickname = UniqueName("handle");
        var interests = UniqueName("interests");
        var employeeNumber = UniqueName("employee_number");
        await CreateAttributeAsync(adminToken, nickname, "String", isUserEditable: true, displayName: "Handle");
        await CreateAttributeAsync(adminToken, interests, "StringList", isUserEditable: true, displayName: "Interests");
        await CreateAttributeAsync(adminToken, employeeNumber, "String", displayName: "Employee number");

        var (userId, _) = await factory.CreateUserWithPasswordAsync("correct-horse-battery-staple");
        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{employeeNumber}\": \"E-4711\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        var session = await factory.CreateSessionAsync(userId);

        // Editable attributes are fields, the one an administrator set is shown.
        var (status, html) = await GetPageAsync(session);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains($"value=\"{nickname}\"", html, StringComparison.Ordinal);
        Assert.Contains($"value=\"{interests}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"value=\"{employeeNumber}\"", html, StringComparison.Ordinal);
        Assert.Contains("E-4711", html, StringComparison.Ordinal);

        (status, html) = await PostAttributesAsync(session, [(nickname, "  ada  "), (interests, "Chess\r\n\r\nMusic\r\n")]);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(AccountModel.AttributesSavedMessage, html, StringComparison.Ordinal);

        var attributes = (await GetUserAsync(userId)).Attributes;
        Assert.Equal("ada", attributes[nickname].GetString());
        Assert.Equal(["Chess", "Music"], attributes[interests].EnumerateArray().Select(entry => entry.GetString()));

        var updated = Assert.Single(await GetEventsAsync(userId.ToString(), AuditEventTypes.Account.ProfileUpdated));
        Assert.Equal(userId, updated.ActorUserId);
        Assert.Equal($"Attributes: {string.Join(", ", new[] { nickname, interests }.Order(StringComparer.Ordinal))}", updated.Details);

        // A User cannot set what only administrators may, even by sending it.
        (status, html) = await PostAttributesAsync(session, [(nickname, "grace"), (employeeNumber, "E-1")]);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("can only be changed by an administrator", html, StringComparison.Ordinal);

        attributes = (await GetUserAsync(userId)).Attributes;
        Assert.Equal("ada", attributes[nickname].GetString());
        Assert.Equal("E-4711", attributes[employeeNumber].GetString());

        // An empty field removes the value.
        (status, _) = await PostAttributesAsync(session, [(nickname, ""), (interests, "Chess\nMusic")]);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False((await GetUserAsync(userId)).Attributes.ContainsKey(nickname));
    }

    [Fact]
    public async Task DataExport_ContainsTheAttributes()
    {
        var adminToken = await GetAdminTokenAsync();
        var name = UniqueName("department");
        await CreateAttributeAsync(adminToken, name, "String");
        var (userId, _) = await factory.CreateUserWithPasswordAsync("correct-horse-battery-staple");
        using (var set = await SetAttributesAsync(adminToken, userId, $"{{\"{name}\": \"Sales\"}}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, set.StatusCode);
        }

        var session = await factory.CreateSessionAsync(userId);

        string antiforgeryToken;
        string antiforgeryCookie;

        using (var pageRequest = new HttpRequestMessage(HttpMethod.Get, DataModel.PagePath))
        {
            pageRequest.Headers.Add("Cookie", $"{SessionCookie.Name}={session}");

            using var page = await _client.SendAsync(pageRequest, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, page.StatusCode);

            (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, DataModel.PagePath)
        {
            Content = new FormUrlEncodedContent([new("__RequestVerificationToken", antiforgeryToken)])
        };
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={session}; {antiforgeryCookie}");
        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var export = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal("Sales", export.GetProperty("profile").GetProperty("attributes").GetProperty(name).GetString());
    }

    [Fact]
    public async Task Permissions_AreChecked()
    {
        var readerId = await factory.CreateUserAsync(PermissionNames.UserAttributes.Read);
        var readerToken = await factory.IssueAccessTokenAsync(readerId, [AdminApiScope.Name]);
        var outsiderId = await factory.CreateUserAsync(PermissionNames.Users.Read);
        var outsiderToken = await factory.IssueAccessTokenAsync(outsiderId, [AdminApiScope.Name]);
        var id = await CreateAttributeAsync(await GetAdminTokenAsync(), UniqueName("guarded"), "String");

        using (var list = await SendAsync(HttpMethod.Get, "/api/user-attributes", readerToken))
        {
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        }

        using (var create = await SendAsync(HttpMethod.Post, "/api/user-attributes", readerToken, new { name = UniqueName("denied"), displayName = "Denied", type = "String" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        }

        using (var update = await SendAsync(HttpMethod.Put, $"/api/user-attributes/{id}", readerToken, new { displayName = "Denied" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        }

        using (var delete = await SendAsync(HttpMethod.Delete, $"/api/user-attributes/{id}", readerToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        }

        using (var outsider = await SendAsync(HttpMethod.Get, "/api/user-attributes", outsiderToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, outsider.StatusCode);
        }
    }

    private static string UniqueName(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    private async Task<string> GetAdminTokenAsync()
    {
        return await factory.IssueAccessTokenAsync(await factory.CreateAdministratorAsync(), [AdminApiScope.Name]);
    }

    private async Task<Guid> CreateAttributeAsync(
        string adminToken,
        string name,
        string type,
        string? pattern = null,
        int? maxLength = null,
        bool isUserEditable = false,
        string displayName = "Attribute")
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/user-attributes", adminToken, new
        {
            name,
            displayName,
            type,
            pattern,
            maxLength,
            isUserEditable
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    private async Task<(string Name, Guid Id)> CreateScopeAsync(string adminToken, params string[] releasedAttributes)
    {
        var name = UniqueName("scope");

        using var response = await SendAsync(HttpMethod.Post, "/api/scopes", adminToken, new { name, displayName = "Scope", releasedAttributes });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var scope = await GetJsonAsync($"/api/scopes/{id}", adminToken);

        Assert.Equal(
            releasedAttributes.Order(StringComparer.Ordinal),
            scope.GetProperty("releasedAttributes").EnumerateArray().Select(attribute => attribute.GetString()));

        return (name, id);
    }

    private async Task<HttpResponseMessage> SetAttributesAsync(string adminToken, Guid userId, string attributesJson)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{userId}")
        {
            Content = new StringContent($"{{\"attributes\": {attributesJson}}}", Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<(string Identifier, Guid Id)> CreateApiAsync(string servedScope, AccessTokenFormat format)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var secretHasher = scope.ServiceProvider.GetRequiredService<ISecretHasher>();

        var identifier = $"https://{Guid.NewGuid():N}.example.com/api";
        var api = Client.Create("Attribute API", ClientType.Confidential);
        api.SetAllowedGrantTypes(GrantTypes.AuthorizationCode);
        api.AddSecret(secretHasher.Hash(Secret), DateTime.UtcNow, expiresAt: null);
        api.SetResourceIdentifier(identifier, allowHttp: false);
        api.SetAccessTokenFormat(format);
        api.ServeScope(await context.Scopes.SingleAsync(served => served.Name == servedScope, TestContext.Current.CancellationToken));

        context.Clients.Add(api);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return (identifier, api.Id);
    }

    private async Task<(Guid ClientId, string RedirectUri)> CreateFirstPartyClientAsync(params string[] scopeNames)
    {
        var (clientId, redirectUri) = await factory.CreatePublicClientAsync(scopeNames);
        await SetFirstPartyAsync(clientId);

        return (clientId, redirectUri);
    }

    private async Task SetFirstPartyAsync(Guid clientId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
        var client = await context.Clients.SingleAsync(client => client.Id == clientId, TestContext.Current.CancellationToken);

        client.SetFirstParty(true);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<string> GetCodeAsync(Guid clientId, string redirectUri, string scope, IReadOnlyList<string> resources, string sessionToken)
    {
        var parameters = AuthorizationCodeFlow.Parameters(clientId, redirectUri, scope)
            .Select(parameter => new KeyValuePair<string, string?>(parameter.Key, parameter.Value))
            .Concat(resources.Select(resource => new KeyValuePair<string, string?>("resource", resource)));

        using var request = new HttpRequestMessage(HttpMethod.Get, QueryHelpers.AddQueryString("/oauth/authorize", parameters));
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.SeeOther, response.StatusCode);

        return QueryHelpers.ParseQuery(response.Headers.Location!.Query)["code"].Single()!;
    }

    private async Task<JsonElement> GetUserInfoAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/oauth/userinfo");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private async Task<JsonElement> IntrospectAsync(Guid callerId, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/oauth/introspect")
        {
            Content = new FormUrlEncodedContent([new("token", token)])
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{callerId}:{Secret}")));

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string accessToken, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<JsonElement> GetJsonAsync(string path, string accessToken)
    {
        using var response = await SendAsync(HttpMethod.Get, path, accessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private async Task<(HttpStatusCode Status, string Html)> GetPageAsync(string sessionToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, AccountModel.PagePath);
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private async Task<(HttpStatusCode Status, string Html)> PostAttributesAsync(string sessionToken, (string Name, string Value)[] values)
    {
        string antiforgeryToken;
        string antiforgeryCookie;

        using (var pageRequest = new HttpRequestMessage(HttpMethod.Get, AccountModel.PagePath))
        {
            pageRequest.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}");

            using var page = await _client.SendAsync(pageRequest, TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, page.StatusCode);

            (antiforgeryToken, antiforgeryCookie) = await AuthorizationCodeFlow.ReadAntiforgeryAsync(page);
        }

        var fields = values
            .SelectMany(value => new KeyValuePair<string, string>[] { new("AttributeNames", value.Name), new("AttributeValues", value.Value) })
            .Append(new("__RequestVerificationToken", antiforgeryToken));

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{AccountModel.PagePath}?handler=Attributes")
        {
            Content = new FormUrlEncodedContent(fields)
        };
        request.Headers.Add("Cookie", $"{SessionCookie.Name}={sessionToken}; {antiforgeryCookie}");

        using var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private async Task<User> GetUserAsync(Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        return await context.Users.AsNoTracking().SingleAsync(user => user.Id == userId, TestContext.Current.CancellationToken);
    }

    private async Task<List<AuditEvent>> GetEventsAsync(string targetId, string? type = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

        return await context.AuditEvents.AsNoTracking()
            .Where(auditEvent => auditEvent.TargetId == targetId && (type == null || auditEvent.Type == type))
            .OrderBy(auditEvent => auditEvent.OccurredAt)
            .ThenBy(auditEvent => auditEvent.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
    }
}
