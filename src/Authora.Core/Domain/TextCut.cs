// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Diagnostics.CodeAnalysis;

namespace Authora.Core.Domain;

/// <summary>
///     Cuts texts to a maximum length without splitting a character outside the basic plane, e.g. an emoji, which is
///     stored as two <see cref="char"/>s: PostgreSQL rejects a text with only one of them.
/// </summary>
internal static class TextCut
{
    /// <summary>
    ///     Cuts a text to a maximum length.
    /// </summary>
    /// <param name="value">The text, or null.</param>
    /// <param name="maxLength">The maximum length, at least 0.</param>
    /// <returns>The text, at most <paramref name="maxLength"/> long, or null.</returns>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? Cut(string? value, int maxLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);

        if (value is null || value.Length <= maxLength)
        {
            return value;
        }

        var length = maxLength > 0 && char.IsHighSurrogate(value[maxLength - 1]) && char.IsLowSurrogate(value[maxLength])
            ? maxLength - 1
            : maxLength;

        return value[..length];
    }

    /// <summary>
    ///     Shortens a text visibly: if it is too long, it is cut and ends with a mark.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="maxLength">The maximum length, including the mark.</param>
    /// <param name="mark">What a shortened text ends with.</param>
    /// <returns>The text, at most <paramref name="maxLength"/> long.</returns>
    public static string Shorten(string value, int maxLength, string mark = "… (shortened)")
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(mark);

        return value.Length <= maxLength ? value : Cut(value, maxLength - mark.Length) + mark;
    }
}
