// Copyright(c) Alan Dutton.
// Licensed under the MIT License.
// See the LICENSE file in the project root for license information.

using System.Text.Json;

namespace Authora.Infrastructure.Persistence.Configurations;

/// <summary>
///     Converts the values of a User's custom attributes (<see cref="Core.Domain.Entities.User.Attributes"/>) to and
///     from the JSON object in the column <c>identity.users."Attributes"</c>.
/// </summary>
internal static class UserAttributesJson
{
    /// <summary>
    ///     Converts the values to a JSON object.
    /// </summary>
    /// <param name="values">The values by Name.</param>
    /// <returns>The JSON object.</returns>
    public static string Serialize(IReadOnlyDictionary<string, JsonElement> values)
    {
        return JsonSerializer.Serialize(values);
    }

    /// <summary>
    ///     Reads the values from a JSON object.
    /// </summary>
    /// <param name="json">The JSON object.</param>
    /// <returns>The values by Name.</returns>
    public static IReadOnlyDictionary<string, JsonElement> Deserialize(string json)
    {
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);

        return values is null
            ? new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            : new Dictionary<string, JsonElement>(values, StringComparer.Ordinal);
    }
}
