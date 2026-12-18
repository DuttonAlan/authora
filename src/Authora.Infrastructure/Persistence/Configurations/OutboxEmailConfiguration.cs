// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Authora.Infrastructure.Persistence.Configurations;

/// <summary>
///     Configures the database mapping of the emails that wait for delivery.
/// </summary>
public sealed class OutboxEmailConfiguration : IEntityTypeConfiguration<OutboxEmail>
{
    /// <summary>
    ///     Name of the table in the <c>auth</c> schema.
    /// </summary>
    internal const string TableName = "email_outbox";

    /// <summary>
    ///     Inserts an email, unless <c>{6}</c> emails wait already: Id, CreatedAt, ExpiresAt, NextAttemptAt, Purpose and
    ///     ProtectedMessage are <c>{0}</c> to <c>{5}</c>. One statement, so a full and an empty table take the same
    ///     queries. Concurrent requests can exceed the limit by a few emails.
    /// </summary>
    internal const string InsertSql =
        "INSERT INTO " + Table + " (\"" + nameof(OutboxEmail.Id) + "\", \"" + nameof(OutboxEmail.CreatedAt)
        + "\", \"" + nameof(OutboxEmail.ExpiresAt) + "\", \"" + nameof(OutboxEmail.NextAttemptAt)
        + "\", \"" + nameof(OutboxEmail.Purpose) + "\", \"" + nameof(OutboxEmail.ProtectedMessage)
        + "\", \"" + nameof(OutboxEmail.Attempts)
        + "\") SELECT {0}, {1}, {2}, {3}, {4}, {5}, 0 WHERE (SELECT count(*) FROM " + Table + ") < {6}";

    /// <summary>
    ///     Claims up to <c>{2}</c> emails due at <c>{1}</c> until <c>{0}</c> and returns them. Rows another instance is
    ///     claiming are skipped, and so are rows it claimed, until the claim times out.
    /// </summary>
    internal const string ClaimSql =
        "WITH due AS MATERIALIZED (SELECT \"" + nameof(OutboxEmail.Id) + "\" AS id FROM " + Table
        + " WHERE \"" + nameof(OutboxEmail.NextAttemptAt) + "\" <= {1} AND (\"" + nameof(OutboxEmail.ClaimedUntil)
        + "\" IS NULL OR \"" + nameof(OutboxEmail.ClaimedUntil) + "\" <= {1}) ORDER BY \"" + nameof(OutboxEmail.NextAttemptAt)
        + "\" LIMIT {2} FOR UPDATE SKIP LOCKED) UPDATE " + Table + " AS email SET \"" + nameof(OutboxEmail.ClaimedUntil)
        + "\" = {0}, \"" + nameof(OutboxEmail.Attempts) + "\" = email.\"" + nameof(OutboxEmail.Attempts)
        + "\" + 1 FROM due WHERE email.\"" + nameof(OutboxEmail.Id) + "\" = due.id RETURNING email.*";

    /// <summary>
    ///     Deletes a batch of emails that expired before a time. Parameters: the time, the batch size.
    /// </summary>
    internal const string DeleteExpiredBatchSql =
        "DELETE FROM " + Table + " WHERE \"" + nameof(OutboxEmail.Id) + "\" IN (SELECT \"" + nameof(OutboxEmail.Id)
        + "\" FROM " + Table + " WHERE \"" + nameof(OutboxEmail.ExpiresAt) + "\" < {0} LIMIT {1})";

    private const string Table = Schemas.Auth + "." + TableName;

    private const int PurposeMaxLength = 50;

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<OutboxEmail> builder)
    {
        builder.ToTable(TableName, Schemas.Auth);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.Purpose)
            .IsRequired()
            .HasMaxLength(PurposeMaxLength);

        builder.Property(x => x.ProtectedMessage)
            .IsRequired();

        builder.HasIndex(x => x.NextAttemptAt);
    }
}
