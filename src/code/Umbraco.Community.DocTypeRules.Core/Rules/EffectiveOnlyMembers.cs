// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The members that exist only in the effective rules of a property or container. They are never stored, and a stored
/// member with such a name does not count.
/// </summary>
internal static class EffectiveOnlyMembers
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase) { "canHide", "hidden", "readOnly" };

    /// <summary>
    /// Copies the unknown members of a stored section without the effective-only ones.
    /// </summary>
    /// <param name="extra">The unknown members.</param>
    /// <returns>A new dictionary, or null when there are no members.</returns>
    public static Dictionary<string, JsonElement>? RemoveFrom(Dictionary<string, JsonElement>? extra)
    {
        var kept = extra?.Where(member => !Names.Contains(member.Key)).ToDictionary();
        return kept is { Count: > 0 } ? kept : null;
    }
}
