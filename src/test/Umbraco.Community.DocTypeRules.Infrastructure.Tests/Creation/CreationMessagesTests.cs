// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Creation;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Creation;

/// <summary>
/// Tests for <see cref="CreationMessages"/>: the texts of the spec's Messages table.
/// </summary>
internal sealed class CreationMessagesTests
{
    /// <summary>
    /// Once in CMS.
    /// </summary>
    [Test]
    public void Once_in_cms() =>
        Assert.That(
            CreationMessages.For(CreationRefusal.OnceInCms, "Home page"),
            Is.EqualTo("A page of type \"Home page\" already exists. Only one is allowed in the CMS."));

    /// <summary>
    /// Once under parent.
    /// </summary>
    [Test]
    public void Once_under_parent() =>
        Assert.That(
            CreationMessages.For(CreationRefusal.OnceUnderParent, "Home page"),
            Is.EqualTo("A page of type \"Home page\" already exists here. Only one is allowed under the same parent."));

    /// <summary>
    /// Once under ancestor.
    /// </summary>
    [Test]
    public void Once_under_ancestor() =>
        Assert.That(
            CreationMessages.For(CreationRefusal.OnceUnderAncestor, "Home page"),
            Is.EqualTo("A page of type \"Home page\" already exists in this part of the site. Only one is allowed there."));

    /// <summary>
    /// An allowed page has no message.
    /// </summary>
    [Test]
    public void No_refusal_has_no_message() =>
        Assert.That(
            () => CreationMessages.For(CreationRefusal.None, "Home page"),
            Throws.TypeOf<ArgumentOutOfRangeException>());
}
