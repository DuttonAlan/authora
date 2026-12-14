// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using Authora.Core.Domain.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Authora.Infrastructure.Persistence.Configurations;

/// <summary>
///     Configures the database mapping of the definitions of custom User attributes.
/// </summary>
public sealed class UserAttributeConfiguration : IEntityTypeConfiguration<UserAttribute>
{
    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<UserAttribute> builder)
    {
        builder.ToTable("user_attributes", Schemas.Identity);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever();

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(UserAttribute.NameMaxLength);

        builder.Property(x => x.DisplayName)
            .IsRequired()
            .HasMaxLength(UserAttribute.DisplayNameMaxLength);

        builder.Property(x => x.Description)
            .HasMaxLength(UserAttribute.DescriptionMaxLength);

        builder.Property(x => x.Type)
            .IsRequired();

        builder.Property(x => x.Pattern)
            .HasMaxLength(UserAttribute.PatternMaxLength);

        builder.Property(x => x.IsUserEditable)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .IsRequired();

        builder.HasIndex(x => x.Name)
            .IsUnique();
    }
}
