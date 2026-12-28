// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Groups;

/// <summary>
/// How the user group aliases of a rule are stored and matched. Aliases are compared ignoring case. Rules per user group
/// tidy the screen; they are not access control.
/// </summary>
internal static class GroupAliases
{
    /// <summary>
    /// The longest alias a rule can name.
    /// </summary>
    public const int MaximumLength = 255;

    /// <summary>
    /// Removes duplicates, keeping the first spelling and the order. Aliases are not trimmed or checked.
    /// </summary>
    /// <param name="aliases">The aliases.</param>
    /// <returns>The aliases, or null when there are none.</returns>
    public static List<string>? Normalize(List<string>? aliases) =>
        aliases is null || aliases.Count == 0 ? null : [.. aliases.Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Whether a rule can name this alias.
    /// </summary>
    /// <param name="alias">The alias.</param>
    /// <returns>True when it is not empty, not longer than <see cref="MaximumLength"/>, and has no white space at its start or end.</returns>
    public static bool IsValid(string alias) =>
        !string.IsNullOrWhiteSpace(alias)
        && alias.Length <= MaximumLength
        && !char.IsWhiteSpace(alias[0])
        && !char.IsWhiteSpace(alias[^1]);

    /// <summary>
    /// Whether a rule applies to a user: at least one of the user's groups is listed.
    /// </summary>
    /// <param name="aliases">The aliases of the rule.</param>
    /// <param name="userGroupAliases">The aliases of the user's groups.</param>
    /// <returns>True when the rule applies.</returns>
    public static bool AppliesTo(IEnumerable<string>? aliases, IReadOnlyCollection<string> userGroupAliases) =>
        aliases is not null && aliases.Any(alias => userGroupAliases.Contains(alias, StringComparer.OrdinalIgnoreCase));
}
