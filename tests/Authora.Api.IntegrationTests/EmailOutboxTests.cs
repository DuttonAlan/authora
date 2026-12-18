// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.RegularExpressions;

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.EmailCode;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Email;
using Authora.Core.Application.Users;
using Authora.Core.Domain.Entities;
using Authora.Core.Telemetry;
using Authora.Infrastructure.Cleanup;
using Authora.Infrastructure.Email;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     An Api whose background delivery is off, so the tests deliver the queued emails at the time they need.
/// </summary>
public sealed class EmailOutboxFixture : IAsyncLifetime
{
    public AuthoraApiFactory Factory { get; } = new() { DeliverEmails = false };

    public ValueTask InitializeAsync() => Factory.InitializeAsync();

    public ValueTask DisposeAsync() => Factory.DisposeAsync();
}

/// <summary>
///     Checks the email outbox: emails are stored encrypted, retried until they expire, survive a restart, are sent once
///     by several instances, and storing them does not reveal whether an account exists.
/// </summary>
public sealed partial class EmailOutboxTests(EmailOutboxFixture fixture) : IClassFixture<EmailOutboxFixture>, IAsyncLifetime
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private readonly AuthoraApiFactory _factory = fixture.Factory;

    // Slightly ahead of the clock of the Api, so every email queued by a test is due. Whole seconds, like in the database.
    private readonly MutableTimeProvider _clock = new(
        DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddMinutes(1));

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _factory.EmailSender.Fail = false;
        await InContextAsync(context => context.OutboxEmails.ExecuteDeleteAsync(Cancellation));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task StoredRows_ContainNeitherCodeNorLinkNorAddress()
    {
        var user = await CreateVerifiedUserAsync();

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<EmailCodeIssuer>().IssueAsync(user, Cancellation);

            var sender = scope.ServiceProvider.GetRequiredService<EmailVerificationSender>();
            await sender.QueueAsync(user, await sender.PrepareAsync(user, Cancellation), "of a test", Cancellation);
        }

        var rows = await GetRowsAsync();
        Assert.Equal(2, rows.Count);

        await DeliverAsync();
        var sent = _factory.EmailSender.SentTo(user.Email);
        var code = CodePattern().Match(sent.Single(message => message.Purpose == AuthoraMetrics.EmailPurposes.SignInCode).TextBody).Value;
        var link = LinkPattern().Match(sent.Single(message => message.Purpose == AuthoraMetrics.EmailPurposes.EmailVerification).TextBody).Value;
        Assert.NotEmpty(code);
        Assert.NotEmpty(link);

        foreach (var row in rows)
        {
            string[] stored = [row.ProtectedMessage, Encoding.Latin1.GetString(Convert.FromBase64String(row.ProtectedMessage)), row.Purpose];

            foreach (var text in stored)
            {
                Assert.DoesNotContain(code, text, StringComparison.Ordinal);
                Assert.DoesNotContain(link, text, StringComparison.Ordinal);
                Assert.DoesNotContain("https://", text, StringComparison.Ordinal);
                Assert.DoesNotContain(user.Email, text, StringComparison.OrdinalIgnoreCase);
            }
        }

        Assert.Empty(await GetRowsAsync());
    }

    [Fact]
    public async Task FailedEmail_IsRetriedWithBackoff_AndDeletedOnceSent()
    {
        var address = await EnqueueAsync();
        _factory.EmailSender.Fail = true;
        var attempts = 0;

        foreach (var seconds in new[] { 30, 60, 120, 240, 480, 900, 900 })
        {
            Assert.Equal(1, await DeliverAsync());

            var row = Assert.Single(await GetRowsAsync());
            Assert.Equal(++attempts, row.Attempts);
            Assert.Null(row.ClaimedUntil);
            Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddSeconds(seconds), row.NextAttemptAt);

            // Not before its time.
            _clock.Advance(TimeSpan.FromSeconds(seconds - 1));
            Assert.Equal(0, await DeliverAsync());
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        _factory.EmailSender.Fail = false;
        Assert.Equal(1, await DeliverAsync());

        Assert.Single(_factory.EmailSender.SentTo(address));
        Assert.Empty(await GetRowsAsync());
    }

    [Fact]
    public async Task ExpiredEmail_IsNotSent_ButDeletedAndCounted()
    {
        using var counter = new MetricCollector<long>(
            _factory.Services.GetRequiredService<IMeterFactory>(),
            AuthoraTelemetry.Name,
            AuthoraMetrics.Instruments.EmailsSent);
        var address = await EnqueueAsync(TimeSpan.FromMinutes(10));

        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(1, await DeliverAsync());

        Assert.Empty(_factory.EmailSender.SentTo(address));
        Assert.Empty(await GetRowsAsync());
        Assert.Equal("expired", Assert.Single(counter.GetMeasurementSnapshot()).Tags["result"]);
    }

    [Fact]
    public async Task FailedEmail_IsGivenUp_WhenTheNextAttemptWouldBeTooLate()
    {
        // One minute has passed on the clock of the delivery, so 20 seconds are left: less than the first wait.
        await EnqueueAsync(TimeSpan.FromSeconds(80));
        _factory.EmailSender.Fail = true;

        Assert.Equal(1, await DeliverAsync());

        Assert.Empty(await GetRowsAsync());
    }

    [Fact]
    public async Task ClaimedEmail_OfACrashedInstance_IsSentAfterTheClaimTimedOut()
    {
        var address = await EnqueueAsync();
        var claimedUntil = (_clock.GetUtcNow() + EmailOutboxDispatcher.ClaimTimeout).UtcDateTime;
        await InContextAsync(context => context.OutboxEmails.ExecuteUpdateAsync(
            setters => setters.SetProperty(email => email.ClaimedUntil, claimedUntil).SetProperty(email => email.Attempts, 1),
            Cancellation));

        Assert.Equal(0, await DeliverAsync());

        _clock.Advance(EmailOutboxDispatcher.ClaimTimeout);
        Assert.Equal(1, await DeliverAsync());
        Assert.Single(_factory.EmailSender.SentTo(address));
    }

    [Fact]
    public async Task RolledBackTransaction_DiscardsTheEmail()
    {
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
            await using var transaction = await context.Database.BeginTransactionAsync(Cancellation);

            Assert.True(await scope.ServiceProvider.GetRequiredService<IEmailQueue>()
                .TryEnqueueAsync(Message("rollback@example.com"), Lifetime, Cancellation));
        }

        Assert.Empty(await GetRowsAsync());
    }

    [Fact]
    public async Task FullOutbox_RefusesEmails_AndTheCallersReportIt()
    {
        var user = await CreateVerifiedUserAsync();
        await InContextAsync(context => context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO auth.email_outbox ("Id", "CreatedAt", "ExpiresAt", "NextAttemptAt", "Attempts", "Purpose", "ProtectedMessage")
            SELECT gen_random_uuid(), now(), now() + interval '1 day', now(), 0, 'other', 'x' FROM generate_series(1, {EmailOutbox.Capacity})
            """,
            Cancellation));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            Assert.False(await services.GetRequiredService<IEmailQueue>().TryEnqueueAsync(Message("full@example.com"), Lifetime, Cancellation));

            // The browser gets a token as always; only the audit log tells that no code was sent.
            Assert.NotEmpty(await services.GetRequiredService<EmailCodeIssuer>().IssueAsync(user, Cancellation));

            var sender = services.GetRequiredService<EmailVerificationSender>();
            await sender.QueueAsync(user, await sender.PrepareAsync(user, Cancellation), "of a test", Cancellation);
        }

        var details = await InContextAsync(context => context.AuditEvents
            .Where(auditEvent => auditEvent.TargetId == user.Id.ToString())
            .Where(auditEvent => auditEvent.Type == AuditEventTypes.Account.SignInCodeRequested
                || auditEvent.Type == AuditEventTypes.Users.EmailVerificationSent)
            .OrderBy(auditEvent => auditEvent.OccurredAt)
            .Select(auditEvent => auditEvent.Details)
            .ToListAsync(Cancellation));

        Assert.Equal(["The email queue is full", "Not sent, because the email queue is full (of a test)"], details);
        Assert.Equal(EmailOutbox.Capacity, (await GetRowsAsync()).Count);
    }

    [Fact]
    public async Task SignInCode_RunsTheSameQueries_WhetherOrNotItIsSent()
    {
        var recorder = new QueryRecorder();
        await using var recorded = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.ConfigureDbContext<AuthoraContext>(options => options.AddInterceptors(recorder, recorder.Transactions))));

        var known = await CreateVerifiedUserAsync();
        var unverified = await CreateUserAsync(verified: false);

        async Task<List<string>> RecordAsync(User? user)
        {
            await using var scope = recorded.Services.CreateAsyncScope();
            var issuer = scope.ServiceProvider.GetRequiredService<EmailCodeIssuer>();
            recorder.Start(scope.ServiceProvider.GetRequiredService<AuthoraContext>());

            await issuer.IssueAsync(user, Cancellation);

            return recorder.Stop();
        }

        // Loads the Branding into the cache.
        await RecordAsync(null);

        var sent = await RecordAsync(known);

        Assert.Contains(sent, query => query.Contains("INSERT INTO auth.email_outbox", StringComparison.Ordinal));
        Assert.Equal(sent, await RecordAsync(null));
        Assert.Equal(sent, await RecordAsync(unverified));

        // Only the email to the known User is kept.
        Assert.Single(await GetRowsAsync());
    }

    [Fact]
    public async Task Cleanup_DeletesExpiredEmailsThatWereNotPickedUp()
    {
        await EnqueueAsync(TimeSpan.FromMinutes(10));
        await EnqueueAsync();

        await using var scope = _factory.Services.CreateAsyncScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<ExpiredDataCleaner>().CleanAsync(DateTime.UtcNow.AddHours(2), Cancellation));

        Assert.True(Assert.Single(await GetRowsAsync()).ExpiresAt > DateTime.UtcNow.AddHours(2));
    }

    [Fact]
    public async Task PendingEmails_AreCounted_WithTheAgeOfTheOldest()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();

        Assert.Equal(0, await queue.CountPending(Cancellation));
        Assert.Null(await queue.GetOldestPendingCreatedAt(Cancellation));

        await EnqueueAsync();
        await EnqueueAsync();

        Assert.Equal(2, await queue.CountPending(Cancellation));
        Assert.Equal((await GetRowsAsync()).Min(email => email.CreatedAt), await queue.GetOldestPendingCreatedAt(Cancellation));
    }

    [Fact]
    public async Task Outbox_SurvivesARestart()
    {
        // Shares the database, with its background delivery on. The mail server does not answer.
        var stopped = new AuthoraApiFactory(_factory) { ShutdownTimeout = TimeSpan.FromSeconds(1) };
        string address;

        try
        {
            stopped.EmailSender.Hold();
            address = await EnqueueAsync(factory: stopped);
            await stopped.EmailSender.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        }
        finally
        {
            await stopped.DisposeAsync();
        }

        Assert.Empty(stopped.EmailSender.SentTo(address));
        Assert.Single(await GetRowsAsync());

        await using var restarted = new AuthoraApiFactory(_factory);
        _ = restarted.Server;

        Assert.Single(await restarted.EmailSender.WaitForAsync(address));
    }

    [Fact]
    public async Task QueuedEmail_IsSentWithoutWaitingForTheNextPoll()
    {
        await using var delivering = new AuthoraApiFactory(_factory);
        _ = delivering.Server;
        var stopwatch = Stopwatch.StartNew();

        // One after another: with polling only, each would wait for a poll of its own.
        for (var count = 0; count < 5; count++)
        {
            await delivering.EmailSender.WaitForAsync(await EnqueueAsync(factory: delivering));
        }

        Assert.True(stopwatch.Elapsed < 3 * BackgroundEmailDeliveryService.PollInterval, $"Took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task TwoInstances_SendEachEmailOnce()
    {
        await using var instances = new AuthoraInstances();
        instances.First.DeliverEmails = false;
        instances.Second.DeliverEmails = false;
        await instances.InitializeAsync();
        var addresses = new List<string>();

        for (var count = 0; count < 40; count++)
        {
            addresses.Add(await EnqueueAsync(factory: instances.All[count % 2]));
        }

        async Task DrainAsync(AuthoraApiFactory factory)
        {
            while (await DeliverAsync(factory) > 0)
            {
            }
        }

        // Two deliveries per instance compete for the same emails.
        await Task.WhenAll(instances.All.Concat(instances.All).Select(factory => Task.Run(() => DrainAsync(factory))));

        Assert.All(addresses, address => Assert.Single(instances.All.SelectMany(factory => factory.EmailSender.SentTo(address))));
        Assert.Empty(await GetRowsAsync(instances.First));
    }

    private static EmailMessage Message(string address) => new(address, null, "Subject", "text", "<p>html</p>");

    private async Task<string> EnqueueAsync(TimeSpan? lifetime = null, AuthoraApiFactory? factory = null)
    {
        var address = $"{Guid.NewGuid():N}@example.com";

        await using var scope = (factory ?? _factory).Services.CreateAsyncScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<IEmailQueue>().TryEnqueueAsync(Message(address), lifetime ?? Lifetime, Cancellation));

        return address;
    }

    private async Task<int> DeliverAsync(AuthoraApiFactory? factory = null)
    {
        await using var scope = (factory ?? _factory).Services.CreateAsyncScope();
        var dispatcher = ActivatorUtilities.CreateInstance<EmailOutboxDispatcher>(scope.ServiceProvider, _clock);

        return await dispatcher.DeliverBatchAsync(Cancellation, Cancellation);
    }

    private Task<User> CreateVerifiedUserAsync() => CreateUserAsync(verified: true);

    private async Task<User> CreateUserAsync(bool verified)
    {
        var id = await _factory.CreateUserAsync();

        return await InContextAsync(async context =>
        {
            var user = await context.Users.SingleAsync(user => user.Id == id, Cancellation);

            if (verified)
            {
                user.MarkEmailVerified(DateTime.UtcNow);
                await context.SaveChangesAsync(Cancellation);
            }

            return user;
        });
    }

    private Task<List<OutboxEmail>> GetRowsAsync(AuthoraApiFactory? factory = null)
        => InContextAsync(context => context.OutboxEmails.AsNoTracking().ToListAsync(Cancellation), factory);

    private async Task<T> InContextAsync<T>(Func<AuthoraContext, Task<T>> action, AuthoraApiFactory? factory = null)
    {
        await using var scope = (factory ?? _factory).Services.CreateAsyncScope();

        return await action(scope.ServiceProvider.GetRequiredService<AuthoraContext>());
    }

    [GeneratedRegex(@"\b[0-9]{6}\b")]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"https://\S+token\S+")]
    private static partial Regex LinkPattern();

    /// <summary>
    ///     Records the SQL of one DbContext and how its transactions and savepoints are used. Keeping and discarding an
    ///     email differ only in how the savepoint ends, which is one round trip either way.
    /// </summary>
    private sealed class QueryRecorder : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> _queries = new();

        private DbContext? _context;

        public QueryRecorder() => Transactions = new TransactionRecorder(this);

        public TransactionRecorder Transactions { get; }

        public void Start(DbContext context)
        {
            _queries.Clear();
            _context = context;
        }

        public List<string> Stop()
        {
            _context = null;

            return [.. _queries];
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Record(eventData.Context, command.CommandText);

            return new(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Record(eventData.Context, command.CommandText);

            return new(result);
        }

        private void Record(DbContext? context, string query)
        {
            if (context is not null && ReferenceEquals(context, _context))
            {
                _queries.Enqueue(query);
            }
        }

        public sealed class TransactionRecorder(QueryRecorder recorder) : DbTransactionInterceptor
        {
            public override Task CreatedSavepointAsync(DbTransaction transaction, TransactionEventData eventData, CancellationToken cancellationToken = default)
                => RecordAsync(eventData, "create savepoint");

            public override Task ReleasedSavepointAsync(DbTransaction transaction, TransactionEventData eventData, CancellationToken cancellationToken = default)
                => RecordAsync(eventData, "end savepoint");

            public override Task RolledBackToSavepointAsync(DbTransaction transaction, TransactionEventData eventData, CancellationToken cancellationToken = default)
                => RecordAsync(eventData, "end savepoint");

            public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
                => RecordAsync(eventData, "commit");

            private Task RecordAsync(TransactionEventData eventData, string action)
            {
                recorder.Record(eventData.Context, action);

                return Task.CompletedTask;
            }
        }
    }
}
