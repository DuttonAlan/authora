// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Abstractions;
using Authora.Core.Application.Account.RequestPasswordReset;
using Authora.Core.Application.Audit;
using Authora.Core.Application.Email;
using Authora.Core.Application.Registration.Request;
using Authora.Core.Domain.Entities;
using Authora.Infrastructure.Email;
using Authora.Infrastructure.Persistence;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Authora.Api.IntegrationTests;

/// <summary>
///     Checks that the background email delivery and the background handling of password reset requests finish their
///     queues when the server stops, within the shutdown timeout, accept nothing new afterwards, and end when they are
///     disposed without being stopped.
/// </summary>
public sealed class BackgroundEmailShutdownTests
{
    private const string Password = "correct horse battery staple";

    private const int DisposeAttempts = 10;

    [Fact]
    public async Task HostStop_SendsTheLinksOfQueuedPasswordResetsFirst()
    {
        var factory = new AuthoraApiFactory();
        await factory.InitializeAsync();

        try
        {
            var (_, first) = await factory.CreateUserWithPasswordAsync(Password);
            var (_, second) = await factory.CreateUserWithPasswordAsync(Password);
            var queue = factory.Services.GetRequiredService<IPasswordResetRequestQueue>();

            // The mail server is slow: the first link waits in the sender, the second request in the queue.
            factory.EmailSender.Hold();
            Assert.True(queue.TryEnqueue(new QueuedPasswordResetRequest(first, AuditActor.System)));
            Assert.True(queue.TryEnqueue(new QueuedPasswordResetRequest(second, AuditActor.System)));
            await factory.EmailSender.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            // Stopping the host waits for the queue, which accepts no new requests meanwhile.
            var stop = factory.DisposeAsync().AsTask();
            await WaitUntilClosedAsync(queue);

            factory.EmailSender.Release();
            await stop.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            Assert.Single(factory.EmailSender.SentTo(first));
            Assert.Single(factory.EmailSender.SentTo(second));
        }
        finally
        {
            factory.EmailSender.Release();
            await factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task HostStop_GivesUpOnQueuedPasswordResetsWhenTheShutdownTimeoutPasses()
    {
        var factory = new AuthoraApiFactory { ShutdownTimeout = TimeSpan.FromSeconds(1) };
        await factory.InitializeAsync();

        try
        {
            var (_, first) = await factory.CreateUserWithPasswordAsync(Password);
            var (_, second) = await factory.CreateUserWithPasswordAsync(Password);
            var queue = factory.Services.GetRequiredService<IPasswordResetRequestQueue>();

            // The mail server never answers.
            factory.EmailSender.Hold();
            Assert.True(queue.TryEnqueue(new QueuedPasswordResetRequest(first, AuditActor.System)));
            Assert.True(queue.TryEnqueue(new QueuedPasswordResetRequest(second, AuditActor.System)));
            await factory.EmailSender.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            await factory.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

            // The link in progress is cancelled, the queued request is not handled.
            await factory.EmailSender.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.Empty(factory.EmailSender.SentTo(first));
            Assert.Empty(factory.EmailSender.SentTo(second));
        }
        finally
        {
            factory.EmailSender.Release();
            await factory.DisposeAsync();
        }
    }

    [Fact]
    public async Task Dispose_WithoutStop_CancelsTheEmailInProgress()
    {
        var queue = new BackgroundEmailQueue(NullLogger<BackgroundEmailQueue>.Instance);
        var sender = new GatedEmailSender();
        using var service = new BackgroundEmailDeliveryService(queue, sender, NullLogger<BackgroundEmailDeliveryService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);
        Assert.True(queue.TryEnqueue(Message("first")));
        await sender.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        service.Dispose();

        await sender.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task Dispose_WithoutStop_EndsTheWorkersWaitingForTheirQueues()
    {
        using var emailService = new BackgroundEmailDeliveryService(
            new BackgroundEmailQueue(NullLogger<BackgroundEmailQueue>.Instance),
            new GatedEmailSender(),
            NullLogger<BackgroundEmailDeliveryService>.Instance);

        await using var provider = new ServiceCollection().BuildServiceProvider();
        using var resetService = new BackgroundPasswordResetService(
            new BackgroundPasswordResetQueue(NullLogger<BackgroundPasswordResetQueue>.Instance),
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BackgroundPasswordResetService>.Instance);

        BackgroundService[] services = [emailService, resetService];

        foreach (var service in services)
        {
            await service.StartAsync(TestContext.Current.CancellationToken);
            service.Dispose();

            // Ended either way: by the loop, or as cancelled if the worker had not started its loop yet.
            await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            Assert.True(service.ExecuteTask.IsCompleted);
        }
    }

    [Fact]
    public async Task Stop_SendsTheQueuedEmailsFirst()
    {
        var queue = new BackgroundEmailQueue(NullLogger<BackgroundEmailQueue>.Instance);
        var sender = new GatedEmailSender();
        using var service = new BackgroundEmailDeliveryService(queue, sender, NullLogger<BackgroundEmailDeliveryService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);

        Assert.True(queue.TryEnqueue(Message("first")));
        Assert.True(queue.TryEnqueue(Message("second")));
        Assert.True(queue.TryEnqueue(Message("third")));

        // The delivery waits in the first email while the server begins to stop.
        await sender.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        var stop = service.StopAsync(CancellationToken.None);

        Assert.False(queue.TryEnqueue(Message("too late")));
        Assert.False(stop.IsCompleted);

        sender.Release.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(["first", "second", "third"], sender.Sent);
    }

    [Fact]
    public async Task Stop_GivesUpWhenTheShutdownTimeoutPasses()
    {
        var queue = new BackgroundEmailQueue(NullLogger<BackgroundEmailQueue>.Instance);
        var sender = new GatedEmailSender();
        using var service = new BackgroundEmailDeliveryService(queue, sender, NullLogger<BackgroundEmailDeliveryService>.Instance);

        await service.StartAsync(TestContext.Current.CancellationToken);

        Assert.True(queue.TryEnqueue(Message("first")));
        Assert.True(queue.TryEnqueue(Message("second")));
        await sender.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The mail server never answers; the host's shutdown timeout ends the wait.
        using var shutdownTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        await service.StopAsync(shutdownTimeout.Token).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // The email in progress is cancelled, the queued one is not sent.
        await sender.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task DisposeRightAfterStop_StillCancelsTheEmailInProgress()
    {
        var sender = new FakeEmailSender();

        await AssertDisposeAfterStopCancelsAsync(sender, _ =>
        {
            var queue = new BackgroundEmailQueue(NullLogger<BackgroundEmailQueue>.Instance);
            Assert.True(queue.TryEnqueue(Message("first")));

            return new BackgroundEmailDeliveryService(queue, sender, NullLogger<BackgroundEmailDeliveryService>.Instance);
        });
    }

    [Fact]
    public async Task DisposeRightAfterStop_StillCancelsThePasswordResetAndTheRegistrationInProgress()
    {
        await using var factory = new AuthoraApiFactory();
        await factory.InitializeAsync();

        var scopeFactory = factory.Services.GetRequiredService<IServiceScopeFactory>();
        var emails = new List<string>();

        // A new User per attempt, because the number of links per address is limited.
        for (var attempt = 0; attempt < DisposeAttempts; attempt++)
        {
            var (_, email) = await factory.CreateUserWithPasswordAsync(Password);
            emails.Add(email);
        }

        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AuthoraContext>();
            var policy = await context.RegistrationPolicies.SingleOrDefaultAsync(TestContext.Current.CancellationToken)
                ?? context.Add(RegistrationPolicy.CreateDefault()).Entity;
            policy.Update(enabled: true, policy.AllowAccountDeletion);
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await AssertDisposeAfterStopCancelsAsync(factory.EmailSender, attempt =>
        {
            var queue = new BackgroundPasswordResetQueue(NullLogger<BackgroundPasswordResetQueue>.Instance);
            Assert.True(queue.TryEnqueue(new QueuedPasswordResetRequest(emails[attempt], AuditActor.System)));

            return new BackgroundPasswordResetService(queue, scopeFactory, NullLogger<BackgroundPasswordResetService>.Instance);
        });

        await AssertDisposeAfterStopCancelsAsync(factory.EmailSender, attempt =>
        {
            var queue = new BackgroundRegistrationQueue(NullLogger<BackgroundRegistrationQueue>.Instance);
            Assert.True(queue.TryEnqueue(new QueuedRegistrationRequest($"new-{attempt}@example.com", "New", "User", null)));

            return new BackgroundRegistrationService(queue, scopeFactory, NullLogger<BackgroundRegistrationService>.Instance);
        });
    }

    // At the shutdown timeout the host stops waiting for StopAsync and disposes the service, while the cancellation
    // started by StopAsync may not have reached the email yet. Which one is first varies, hence several attempts.
    private static async Task AssertDisposeAfterStopCancelsAsync(FakeEmailSender sender, Func<int, BackgroundService> createService)
    {
        for (var attempt = 0; attempt < DisposeAttempts; attempt++)
        {
            sender.Hold();

            using var service = createService(attempt);

            try
            {
                await service.StartAsync(TestContext.Current.CancellationToken);
                await sender.Waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

                // The shutdown timeout has already passed.
                var stop = service.StopAsync(new CancellationToken(canceled: true));
                service.Dispose();

                await stop.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                await sender.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            }
            finally
            {
                sender.Release();
            }
        }

        Assert.Empty(sender.Sent);
    }

    // A request accepted meanwhile is for an unknown address, so it sends nothing.
    private static async Task WaitUntilClosedAsync(IPasswordResetRequestQueue queue)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        while (queue.TryEnqueue(new QueuedPasswordResetRequest("unknown@example.com", AuditActor.System)))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    private static EmailMessage Message(string subject) => new("user@example.com", null, subject, "text", "<p>html</p>");

    // Holds the delivery in the first email until the test releases it.
    private sealed class GatedEmailSender : IEmailSender
    {
        private readonly List<string> _sent = [];

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsEnabled => true;

        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<string> Sent
        {
            get
            {
                lock (_sent)
                {
                    return [.. _sent];
                }
            }
        }

        public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();

            try
            {
                await Release.Task.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled.TrySetResult();
                throw;
            }

            lock (_sent)
            {
                _sent.Add(message.Subject);
            }
        }
    }
}
