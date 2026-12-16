// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

namespace Authora.Infrastructure.Persistence;

/// <summary>
///     Settings of the database, bound from the section <see cref="SectionName"/>. The connection string is
///     <c>ConnectionStrings:Database</c>.
/// </summary>
public sealed class DatabaseOptions
{
    /// <summary>
    ///     The configuration section of the settings.
    /// </summary>
    public const string SectionName = "Authora:Database";

    /// <summary>
    ///     Whether Authora applies pending migrations when it starts. Off by default, so a new version never changes the
    ///     database before it was backed up, and because the database user must own the schema for it.
    /// </summary>
    public bool MigrateAtStartup { get; set; }
}
