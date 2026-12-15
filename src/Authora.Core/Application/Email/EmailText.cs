// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text;
using System.Text.RegularExpressions;

namespace Authora.Core.Application.Email;

/// <summary>
///     Fills the placeholders in the texts of an email. A placeholder is written as <c>{{name}}</c>, with
///     optional spaces inside the braces.
/// </summary>
public static partial class EmailText
{
    /// <summary>
    ///     Fills the placeholders of a single line, e.g. the subject. An empty optional placeholder becomes empty text.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="values">The values by placeholder name; null for an empty optional one.</param>
    /// <returns>The filled text.</returns>
    public static string FillLine(string text, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(values);

        return PlaceholderPattern().Replace(text, match => Value(match, values) ?? string.Empty);
    }

    /// <summary>
    ///     Fills the placeholders of a text with paragraphs. Paragraphs are separated by an empty line; a paragraph
    ///     with an empty optional placeholder is left out.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="values">The values by placeholder name; null for an empty optional one.</param>
    /// <returns>The paragraphs, each as its lines.</returns>
    public static IReadOnlyList<IReadOnlyList<string>> FillParagraphs(string text, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(values);

        var paragraphs = new List<IReadOnlyList<string>>();
        var lines = new List<string>();

        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                Add(paragraphs, lines, values);
                lines = [];
            }
            else
            {
                lines.Add(line.TrimEnd());
            }
        }

        Add(paragraphs, lines, values);

        return paragraphs;
    }

    private static void Add(List<IReadOnlyList<string>> paragraphs, List<string> lines, IReadOnlyDictionary<string, string?> values)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var paragraph = string.Join('\n', lines);

        // A known placeholder without a value, e.g. the reset link when passwords are off, takes its paragraph along.
        var hasEmptyValue = PlaceholderPattern().Matches(paragraph)
            .Any(match => values.TryGetValue(match.Groups["name"].Value.Trim(), out var value) && value is null);

        if (!hasEmptyValue)
        {
            paragraphs.Add(FillLine(paragraph, values).Split('\n'));
        }
    }

    // An unknown placeholder stays as typed, so the tests notice a mistake in the texts.
    private static string? Value(Match match, IReadOnlyDictionary<string, string?> values)
        => values.TryGetValue(match.Groups["name"].Value.Trim(), out var value) ? value : match.Value;

    /// <summary>
    ///     Joins paragraphs as plain text: lines with a line break, paragraphs with an empty line.
    /// </summary>
    /// <param name="paragraphs">The paragraphs.</param>
    /// <returns>The text, or an empty one.</returns>
    internal static string JoinAsText(IReadOnlyList<IReadOnlyList<string>> paragraphs)
    {
        var builder = new StringBuilder();

        foreach (var paragraph in paragraphs)
        {
            if (builder.Length > 0)
            {
                builder.Append("\r\n\r\n");
            }

            builder.AppendJoin("\r\n", paragraph);
        }

        return builder.ToString();
    }

    [GeneratedRegex(@"\{\{(?<name>[^{}]*)\}\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PlaceholderPattern();
}
