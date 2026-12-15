// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

using Authora.Api.Authentication;
using Authora.Api.Pages.Account;
using Authora.Core.Abstractions;
using Authora.Core.Application.Account;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Authorization;
using Authora.Core.Application.Registration;
using Authora.Core.Application.Users.SetPassword;
using Authora.Core.Domain.Entities;
using Authora.Core.Domain.Enums;
using Authora.Core.Telemetry;
using Authora.Infrastructure.Persistence;
using Authora.Infrastructure.Security;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that new passwords known from a data breach are refused wherever a password is set, what is sent to the
///     range API, and that a failing range API does not stop anyone from setting a password.
/// </summary>
public sealed partial class PasswordBreachCheckTests : IClassFixture<AuthoraApiFactory>, IAsyncDisposable
{
    private const string Password = "correct-horse-battery-staple";

    private const string Endpoint = "https://mirror.example.com/range/";

    private readonly AuthoraApiFactory _factory;

    private readonly WebApplicationFactory<Program> _host;

    private readonly HttpClient _client;

    private readonly CollectingLoggerProvider _logs = new();

    public PasswordBreachCheckTests(AuthoraApiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory;
        _host = CreateHost(minimumBreachCount: 1);
        _client = CreateClient(_host);
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _host.DisposeAsync();
        _logs.Dispose();
    }

    [Fact]
    public async Task SetPassword_ByAdministrator_RefusesABreachedPassword()
    {
        var (userId, _) = await _factory.CreateUserWithPasswordAsync(Password);
        var breached = NewBreachedPassword();

        using var refused = await SendAdminAsync(HttpMethod.Put, $"/api/users/{userId}/password", new { password = breached });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("known from a data breach", await refused.Content.ReadAsStringAsync(Cancellation), StringComparison.Ordinal);
        Assert.True(await HasPasswordAsync(userId, Password));

        var clean = NewPassword();
        using var accepted = await SendAdminAsync(HttpMethod.Put, $"/api/users/{userId}/password", new { password = clean });

        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        Assert.True(await HasPasswordAsync(userId, clean));
        Assert.Single(_factory.PwnedPasswords.RequestsFor(clean));
    }

    [Fact]
    public async Task SetPassword_OfAUserTheCallerMayNotActOn_IsDeniedAndRecordedWithoutACheck()
    {
        var callerId = await _factory.CreateUserAsync(PermissionNames.Users.SetPassword);
        var administratorId = await _factory.CreateAdministratorAsync();
        var breached = NewBreachedPassword();

        using var response = await SendAsync(callerId, HttpMethod.Put, $"/api/users/{administratorId}/password", new { password = breached });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(_factory.PwnedPasswords.RequestsFor(breached));

        await using var scope = _factory.Services.CreateAsyncScope();
        var target = administratorId.ToString();
        var auditEvent = await scope.ServiceProvider.GetRequiredService<AuthoraContext>().AuditEvents.SingleAsync(
            auditEvent => auditEvent.Type == AuditEventTypes.Users.PasswordSet && auditEvent.TargetId == target,
            Cancellation);

        Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
        Assert.Equal(callerId, auditEvent.ActorUserId);
    }

    [Fact]
    public async Task SetPassword_OfAnUnknownUser_IsNotFoundWithoutACheck()
    {
        var breached = NewBreachedPassword();

        using var response = await SendAdminAsync(HttpMethod.Put, $"/api/users/{Guid.NewGuid()}/password", new { password = breached });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(_factory.PwnedPasswords.RequestsFor(breached));
    }

    [Fact]
    public async Task CreateUser_RefusesABreachedPassword()
    {
        var email = NewEmail();

        using var refused = await SendAdminAsync(HttpMethod.Post, "/api/users", new { email, firstName = "Ada", lastName = "Lovelace", password = NewBreachedPassword() });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // Nothing was created, so the Email is still free.
        using var accepted = await SendAdminAsync(HttpMethod.Post, "/api/users", new { email, firstName = "Ada", lastName = "Lovelace", password = NewPassword() });

        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_RefusesABreachedPassword_AndOnlyChecksAfterTheCurrentOne()
    {
        var (userId, _) = await _factory.CreateUserWithPasswordAsync(Password);
        var session = await _factory.CreateSessionAsync(userId);
        var breached = NewBreachedPassword();

        await SubmitPasswordAsync(PasswordModel.PagePath, PasswordModel.PagePath, breached, session, ("CurrentPassword", "wrong-password"));
        Assert.Empty(_factory.PwnedPasswords.RequestsFor(breached));

        AssertRefused(await SubmitPasswordAsync(PasswordModel.PagePath, PasswordModel.PagePath, breached, session, ("CurrentPassword", Password)));
        Assert.True(await HasPasswordAsync(userId, Password));

        var clean = NewPassword();
        await SubmitPasswordAsync(PasswordModel.PagePath, PasswordModel.PagePath, clean, session, ("CurrentPassword", Password));
        Assert.True(await HasPasswordAsync(userId, clean));
    }

    [Fact]
    public async Task FirstPassword_RefusesABreachedPassword()
    {
        Guid userId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
            var user = User.CreateWithoutPassword(NewEmail(), "Ada", "Lovelace");
            context.Users.Add(user);
            await context.SaveChangesAsync(Cancellation);
            userId = user.Id;
        }

        var session = await _factory.CreateSessionAsync(userId);

        AssertRefused(await SubmitPasswordAsync(PasswordModel.PagePath, PasswordModel.PagePath, NewBreachedPassword(), session));
        Assert.False(await HasPasswordAsync(userId, password: null));

        var clean = NewPassword();
        await SubmitPasswordAsync(PasswordModel.PagePath, PasswordModel.PagePath, clean, session);
        Assert.True(await HasPasswordAsync(userId, clean));
    }

    [Fact]
    public async Task ResetPassword_RefusesABreachedPassword_AndKeepsTheLink()
    {
        var (userId, email) = await _factory.CreateUserWithPasswordAsync(Password);
        using var sent = await SendAdminAsync(HttpMethod.Post, $"/api/users/{userId}/password-reset");
        Assert.True(sent.IsSuccessStatusCode);

        var token = ReadToken((await _factory.EmailSender.WaitForAsync(email))[0].TextBody);

        await AssertLinkKeepsWorkingAsync(PasswordResetLink.PagePath, PasswordResetLink.TokenParameter, token, () => Task.FromResult(userId));
    }

    [Fact]
    public async Task Invitation_RefusesABreachedPassword_AndKeepsTheLink()
    {
        var email = NewEmail();
        using var created = await SendAdminAsync(HttpMethod.Post, "/api/users", new { email, firstName = "Ada", lastName = "Lovelace" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var token = ReadToken((await _factory.EmailSender.WaitForAsync(email))[0].TextBody);

        await AssertLinkKeepsWorkingAsync(InvitationLink.PagePath, InvitationLink.TokenParameter, token, () => GetUserIdAsync(email));
    }

    [Fact]
    public async Task Registration_RefusesABreachedPassword_AndKeepsTheLink()
    {
        var email = NewEmail();
        string token;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();

            var policy = await context.RegistrationPolicies.SingleOrDefaultAsync(Cancellation) ?? context.Add(RegistrationPolicy.CreateDefault()).Entity;
            policy.Update(enabled: true, requireApproval: false, policy.AllowAccountDeletion);

            token = scope.ServiceProvider.GetRequiredService<ISecretGenerator>().Generate();
            var hash = scope.ServiceProvider.GetRequiredService<ISecretHasher>().Hash(token);
            context.PendingRegistrations.Add(PendingRegistration.Create(hash, email, "Ada", "Lovelace", returnUrl: null, DateTime.UtcNow, TimeSpan.FromHours(1)));
            await context.SaveChangesAsync(Cancellation);
        }

        await AssertLinkKeepsWorkingAsync(RegistrationLink.PagePath, RegistrationLink.TokenParameter, token, () => GetUserIdAsync(email));
    }

    [Fact]
    public async Task Check_SendsOnlyTheHashPrefix_WithPadding()
    {
        var password = NewPassword();

        Assert.False(await IsBreachedAsync(_host, password));

        var request = Assert.Single(_factory.PwnedPasswords.RequestsFor(password));
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri(Endpoint + FakePwnedPasswords.Hash(password)[..5]), request.RequestUri);
        Assert.Equal("true", Assert.Single(request.Headers.GetValues("Add-Padding")));
        Assert.Null(request.Content);

        // Neither the URL of the request nor any part of the hash is logged.
        Assert.DoesNotContain(_logs.Messages, message => message.Contains("mirror.example.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PaddingEntry_DoesNotCountAsBreached()
    {
        var password = NewPassword();
        _factory.PwnedPasswords.Add(password, count: 0);

        Assert.False(await IsBreachedAsync(_host, password));
    }

    [Fact]
    public async Task MinimumBreachCount_AllowsPasswordsSeenLessOften()
    {
        await using var host = CreateHost(minimumBreachCount: 10);
        var rare = NewPassword();
        var frequent = NewPassword();
        _factory.PwnedPasswords.Add(rare, count: 9);
        _factory.PwnedPasswords.Add(frequent, count: 10);

        Assert.False(await IsBreachedAsync(host, rare));
        Assert.True(await IsBreachedAsync(host, frequent));
    }

    [Theory]
    [InlineData("timeout", "No response within")]
    [InlineData("unreachable", "Connection refused")]
    [InlineData("error", "HTTP 503")]
    [InlineData("redirect", "HTTP 302")]
    [InlineData("html", "not a list of hashes")]
    [InlineData("empty", "The response is empty")]
    [InlineData("too large", "")]
    public async Task FailingService_AcceptsThePassword_WithAWarningAndAMetric(string failure, string reason)
    {
        using var checks = Collect(_host);
        var (userId, _) = await _factory.CreateUserWithPasswordAsync(Password);
        var password = NewBreachedPassword();
        _factory.PwnedPasswords.Respond(password, cancellationToken => FailAsync(failure, cancellationToken));

        using var response = await SendAdminAsync(HttpMethod.Put, $"/api/users/{userId}/password", new { password });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(await HasPasswordAsync(userId, password));
        Assert.Contains(_logs.Messages, message => message.Contains("accepted without the check", StringComparison.Ordinal) && message.Contains(reason, StringComparison.Ordinal));
        Assert.Equal(["failed"], Results(checks));
    }

    [Fact]
    public async Task Checks_AreCountedByResult()
    {
        using var checks = Collect(_host);

        Assert.True(await IsBreachedAsync(_host, NewBreachedPassword()));
        Assert.False(await IsBreachedAsync(_host, NewPassword()));

        Assert.Equal(["breached", "not_breached"], Results(checks));
    }

    [Fact]
    public async Task CancelledRequest_IsNotAFailedCheck()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await using var scope = _host.Services.CreateAsyncScope();
        var checker = scope.ServiceProvider.GetRequiredService<IBreachedPasswordChecker>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => checker.IsBreachedAsync(NewPassword(), cancelled.Token));
    }

    [Fact]
    public async Task Startup_LogsAnError_IfTheServiceDoesNotAnswer()
    {
        // Another path than that of the other tests, like a typo in the setting.
        const string Wrong = "https://mirror.example.com/wrong/";
        using var logs = new CollectingLoggerProvider();
        _factory.PwnedPasswords.RespondToPath("/wrong/", () => new HttpResponseMessage(HttpStatusCode.NotFound));

        await using var host = CreateHost(minimumBreachCount: 1, Wrong, logs);
        _ = host.Services;

        var message = await WaitForProbeMessageAsync(logs);

        Assert.Contains(Wrong, message, StringComparison.Ordinal);
        Assert.Contains("HTTP 404", message, StringComparison.Ordinal);

        // Authora runs all the same.
        using var client = CreateClient(host);
        using var health = await client.GetAsync("/health/live", Cancellation);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Startup_RequestsOneRange_AndLogsNothing_IfTheServiceAnswers()
    {
        const string Right = "https://mirror.example.com/probed/";
        using var logs = new CollectingLoggerProvider();
        await using var host = CreateHost(minimumBreachCount: 1, Right, logs);

        await host.Services.GetServices<IHostedService>().OfType<BreachCheckProbeService>().Single().ExecuteTask!;

        Assert.Equal("/probed/00000", Assert.Single(_factory.PwnedPasswords.RequestsTo("/probed/")).RequestUri!.AbsolutePath);
        Assert.DoesNotContain(logs.Messages, message => message.Contains(ProbeMessage, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Check_IsOffByDefault()
    {
        var password = NewBreachedPassword();

        Assert.False(await IsBreachedAsync(_factory, password));
        Assert.Empty(_factory.PwnedPasswords.RequestsFor(password));
    }

    [Theory]
    [InlineData("http://api.example.com/range", 3, 1)]
    [InlineData("not-a-url", 3, 1)]
    [InlineData("https://user:secret@api.example.com/range", 3, 1)]
    [InlineData("https://api.example.com/range?prefix=", 3, 1)]
    [InlineData("https://api.example.com/range#", 3, 1)]
    [InlineData("https://api.example.com/range", 0, 1)]
    [InlineData("https://api.example.com/range", 11, 1)]
    [InlineData("https://api.example.com/range", 3, 0)]
    [InlineData("https://api.example.com/range", 3, BreachCheckOptions.MaxMinimumBreachCount + 1)]
    public void InvalidSettings_AreRefused(string endpoint, int timeoutSeconds, int minimumBreachCount)
    {
        var validator = new BreachCheckOptionsValidator();

        Assert.True(validator.Validate(null, new BreachCheckOptions()).Succeeded);
        Assert.True(validator.Validate(null, new BreachCheckOptions { MinimumBreachCount = BreachCheckOptions.MaxMinimumBreachCount }).Succeeded);
        Assert.True(validator.Validate(null, new BreachCheckOptions
        {
            Endpoint = endpoint,
            Timeout = TimeSpan.FromSeconds(timeoutSeconds),
            MinimumBreachCount = minimumBreachCount
        }).Failed);
    }

    [GeneratedRegex("token=(?<token>[^\\s&\"]+)")]
    private static partial Regex TokenPattern();

    private static string ReadToken(string text) => Uri.UnescapeDataString(TokenPattern().Match(text).Groups["token"].Value);

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private static string NewPassword() => $"unique-{Guid.NewGuid():N}";

    private static async Task<HttpResponseMessage> FailAsync(string failure, CancellationToken cancellationToken)
    {
        switch (failure)
        {
            case "timeout":
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                throw new InvalidOperationException("The delay never ends.");
            case "unreachable":
                throw new HttpRequestException("Connection refused");
            case "error":
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            case "redirect":
                return new HttpResponseMessage(HttpStatusCode.Redirect);
            case "html":
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html><body>Sign in to the network</body></html>") };
            case "empty":
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty) };
            case "too large":
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[PwnedPasswordsChecker.MaxResponseLength + 1]) };
            default:
                throw new ArgumentOutOfRangeException(nameof(failure));
        }
    }

    private static MetricCollector<long> Collect(WebApplicationFactory<Program> host)
        => new(host.Services.GetRequiredService<IMeterFactory>(), AuthoraTelemetry.Name, AuthoraMetrics.Instruments.PasswordBreachChecks);

    private static List<string?> Results(MetricCollector<long> checks)
        => [.. checks.GetMeasurementSnapshot().Select(measurement => measurement.Tags[AuthoraMetrics.Tags.Result] as string)];

    private static async Task<bool> IsBreachedAsync(WebApplicationFactory<Program> host, string password)
    {
        await using var scope = host.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IBreachedPasswordChecker>().IsBreachedAsync(password, Cancellation);
    }

    private static void AssertRefused(string html) => Assert.Contains(BreachedPasswordGuard.BreachedMessage, html, StringComparison.Ordinal);

    private static HttpClient CreateClient(WebApplicationFactory<Program> host) => host.CreateClient(
        new WebApplicationFactoryClientOptions { BaseAddress = AuthoraApiFactory.BaseAddress, AllowAutoRedirect = false, HandleCookies = false });

    private const string ProbeMessage = "known data breaches does not work";

    private static async Task<string> WaitForProbeMessageAsync(CollectingLoggerProvider logs)
    {
        while (true)
        {
            if (logs.Messages.FirstOrDefault(message => message.Contains(ProbeMessage, StringComparison.Ordinal)) is { } message)
            {
                return message;
            }

            await Task.Delay(50, Cancellation);
        }
    }

    private WebApplicationFactory<Program> CreateHost(int minimumBreachCount, string endpoint = Endpoint, CollectingLoggerProvider? logs = null) => _factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Authora:Passwords:BreachCheck:Enabled", "true");
        builder.UseSetting("Authora:Passwords:BreachCheck:Endpoint", endpoint);
        builder.UseSetting("Authora:Passwords:BreachCheck:Timeout", "00:00:01");
        builder.UseSetting("Authora:Passwords:BreachCheck:MinimumBreachCount", $"{minimumBreachCount}");
        builder.ConfigureLogging(logging => logging.AddProvider(logs ?? _logs));
    });

    private string NewBreachedPassword()
    {
        var password = NewPassword();
        _factory.PwnedPasswords.Add(password, count: 1);

        return password;
    }

    // A refused password does not use up the link, a link that does not work causes no request, and the next password works.
    private async Task AssertLinkKeepsWorkingAsync(string path, string tokenParameter, string token, Func<Task<Guid>> getUserId)
    {
        var page = $"{path}?{tokenParameter}={Uri.EscapeDataString(token)}";

        var strangers = NewBreachedPassword();
        await SubmitPasswordAsync(page, path, strangers, sessionToken: null, (tokenParameter, "unknown-token"));
        Assert.Empty(_factory.PwnedPasswords.RequestsFor(strangers));

        AssertRefused(await SubmitPasswordAsync(page, path, NewBreachedPassword(), sessionToken: null, (tokenParameter, token)));

        var clean = NewPassword();
        await SubmitPasswordAsync(page, path, clean, sessionToken: null, (tokenParameter, token));
        Assert.True(await HasPasswordAsync(await getUserId(), clean));
    }

    private async Task<string> SubmitPasswordAsync(string page, string path, string password, string? sessionToken, params (string Name, string Value)[] fields)
    {
        var session = sessionToken is null ? string.Empty : $"{SessionCookie.Name}={sessionToken}; ";

        using var pageRequest = new HttpRequestMessage(HttpMethod.Get, page);
        pageRequest.Headers.TryAddWithoutValidation("Cookie", session);
        using var pageResponse = await _client.SendAsync(pageRequest, Cancellation);
        Assert.Equal(HttpStatusCode.OK, pageResponse.StatusCode);
        var antiforgery = await AuthorizationCodeFlow.ReadAntiforgeryAsync(pageResponse);

        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent(
            [
                .. fields.Select(field => KeyValuePair.Create(field.Name, field.Value)),
                new("NewPassword", password),
                new("ConfirmPassword", password),
                new("__RequestVerificationToken", antiforgery.Token)
            ])
        };
        request.Headers.Add("Cookie", session + antiforgery.Cookie);
        using var response = await _client.SendAsync(request, Cancellation);

        return await response.Content.ReadAsStringAsync(Cancellation);
    }

    private async Task<HttpResponseMessage> SendAdminAsync(HttpMethod method, string path, object? body = null)
        => await SendAsync(await _factory.CreateAdministratorAsync(), method, path, body);

    private async Task<HttpResponseMessage> SendAsync(Guid callerId, HttpMethod method, string path, object? body = null)
    {
        var token = await _factory.IssueAccessTokenAsync(callerId, [AdminApiScope.Name]);

        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await _client.SendAsync(request, Cancellation);
    }

    private async Task<Guid> GetUserIdAsync(string email)
    {
        await using var scope = _factory.Services.CreateAsyncScope();

        return (await scope.ServiceProvider.GetRequiredService<AuthoraContext>().Users.SingleAsync(user => user.Email == email, Cancellation)).Id;
    }

    // Without a password: whether the User has any.
    private async Task<bool> HasPasswordAsync(Guid userId, string? password)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<AuthoraContext>().Users.SingleAsync(user => user.Id == userId, Cancellation);

        return user.PasswordHash is not null
            && (password is null || scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Verify(user.PasswordHash, password) != PasswordVerification.Failed);
    }

    private sealed class CollectingLoggerProvider : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyCollection<string> Messages => _messages;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => _messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
