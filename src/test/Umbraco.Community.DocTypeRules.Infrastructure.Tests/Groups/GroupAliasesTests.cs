// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Groups;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Groups;

/// <summary>
/// Tests for <see cref="GroupAliases"/>.
/// </summary>
internal sealed class GroupAliasesTests
{
    /// <summary>
    /// Duplicates are removed ignoring case; the first spelling and the order are kept.
    /// </summary>
    [Test]
    public void Normalize_removes_duplicates_ignoring_case()
    {
        Assert.That(GroupAliases.Normalize(["a", "A", "b"]), Is.EqualTo(new[] { "a", "b" }));
    }

    /// <summary>
    /// Normalizing does not trim or drop aliases that are not valid; that is for validation.
    /// </summary>
    [Test]
    public void Normalize_keeps_invalid_aliases()
    {
        Assert.That(GroupAliases.Normalize([string.Empty, " a ", "a"]), Is.EqualTo(new[] { string.Empty, " a ", "a" }));
    }

    /// <summary>
    /// An empty list is the same as none.
    /// </summary>
    [Test]
    public void Normalize_gives_null_for_no_aliases()
    {
        Assert.Multiple(() =>
        {
            Assert.That(GroupAliases.Normalize([]), Is.Null);
            Assert.That(GroupAliases.Normalize(null), Is.Null);
        });
    }

    /// <summary>
    /// An alias is a string of 1 to 255 characters, without white space at its start or end.
    /// </summary>
    [Test]
    public void IsValid_rejects_empty_white_space_and_too_long()
    {
        Assert.Multiple(() =>
        {
            Assert.That(GroupAliases.IsValid(null!), Is.False);
            Assert.That(GroupAliases.IsValid(string.Empty), Is.False);
            Assert.That(GroupAliases.IsValid("  "), Is.False);
            Assert.That(GroupAliases.IsValid(" editor"), Is.False);
            Assert.That(GroupAliases.IsValid("editor\t"), Is.False);
            Assert.That(GroupAliases.IsValid("chief editor"), Is.True);
            Assert.That(GroupAliases.IsValid(new string('x', 256)), Is.False);
            Assert.That(GroupAliases.IsValid(new string('x', 255)), Is.True);
        });
    }

    /// <summary>
    /// A rule applies when one of the user's groups is listed, ignoring case.
    /// </summary>
    [Test]
    public void AppliesTo_matches_any_group_ignoring_case()
    {
        Assert.Multiple(() =>
        {
            Assert.That(GroupAliases.AppliesTo(["Editor"], ["editor", "writer"]), Is.True);
            Assert.That(GroupAliases.AppliesTo(["admin"], ["editor"]), Is.False);
            Assert.That(GroupAliases.AppliesTo(null, ["editor"]), Is.False);
        });
    }
}
