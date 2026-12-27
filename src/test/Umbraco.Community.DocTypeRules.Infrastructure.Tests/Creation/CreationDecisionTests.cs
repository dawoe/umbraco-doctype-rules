// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Moq;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Creation;

/// <summary>
/// Tests for <see cref="CreationDecision"/>: the rows of the spec's Behaviour table. The query mock is strict, so a
/// count that is not set up, or that gets another page to leave out, fails the test.
/// </summary>
internal sealed class CreationDecisionTests
{
    private const int Root = -1;
    private const int Parent = 1100;
    private const int Boundary = 1050;
    private const int Moving = 1200;

    private static readonly Guid Type = Guid.NewGuid();
    private static readonly Guid BoundaryType = Guid.NewGuid();

    private Mock<ICreationCountQuery> query = null!;
    private CreationDecision decision = null!;

    /// <summary>
    /// A new query and decision for every test.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.query = new Mock<ICreationCountQuery>(MockBehavior.Strict);
        this.decision = new CreationDecision(this.query.Object);
    }

    /// <summary>
    /// Once in CMS: allowed while no page of the type exists anywhere, whatever the parent.
    /// </summary>
    /// <param name="parentId">The parent of the new page.</param>
    /// <param name="exceptPageId">The page that does not count.</param>
    /// <param name="count">The number of pages of the type.</param>
    [Test]
    public void Once_in_cms(
        [Values(Root, Parent)] int parentId,
        [Values(null, Moving)] int? exceptPageId,
        [Values(0, 1, 2)] int count)
    {
        this.query.Setup(q => q.CountInTree(Type, exceptPageId)).Returns(count);

        CreationRefusal result = this.Decide(CreationMode.OnceInCms, parentId, exceptPageId);

        Assert.That(result, Is.EqualTo(count > 0 ? CreationRefusal.OnceInCms : CreationRefusal.None));
    }

    /// <summary>
    /// Once under parent: allowed while no page of the type exists among the children of the parent, or among the
    /// root pages.
    /// </summary>
    /// <param name="parentId">The parent of the new page.</param>
    /// <param name="exceptPageId">The page that does not count.</param>
    /// <param name="count">The number of pages of the type under the parent.</param>
    [Test]
    public void Once_under_parent(
        [Values(Root, Parent)] int parentId,
        [Values(null, Moving)] int? exceptPageId,
        [Values(0, 1, 2)] int count)
    {
        this.query.Setup(q => q.CountChildren(parentId, Type, exceptPageId)).Returns(count);

        CreationRefusal result = this.Decide(CreationMode.OnceUnderParent, parentId, exceptPageId);

        Assert.That(result, Is.EqualTo(count > 0 ? CreationRefusal.OnceUnderParent : CreationRefusal.None));
    }

    /// <summary>
    /// Once under ancestor: allowed while no page of the type exists below the nearest page of a boundary type.
    /// </summary>
    /// <param name="exceptPageId">The page that does not count.</param>
    /// <param name="count">The number of pages of the type below the boundary.</param>
    [Test]
    public void Once_under_ancestor_below_a_boundary(
        [Values(null, Moving)] int? exceptPageId,
        [Values(0, 1, 2)] int count)
    {
        this.SetUpBoundary(Parent, Boundary);
        this.query.Setup(q => q.CountBelow(Boundary, Type, exceptPageId)).Returns(count);

        CreationRefusal result = this.Decide(CreationMode.OnceUnderAncestor, Parent, exceptPageId);

        Assert.That(result, Is.EqualTo(count > 0 ? CreationRefusal.OnceUnderAncestor : CreationRefusal.None));
    }

    /// <summary>
    /// Once under ancestor: allowed without a count when there is no page of a boundary type, also at the root.
    /// </summary>
    /// <param name="parentId">The parent of the new page.</param>
    /// <param name="exceptPageId">The page that does not count.</param>
    [Test]
    public void Once_under_ancestor_without_a_boundary(
        [Values(Root, Parent)] int parentId,
        [Values(null, Moving)] int? exceptPageId)
    {
        this.SetUpBoundary(parentId, null);

        CreationRefusal result = this.Decide(CreationMode.OnceUnderAncestor, parentId, exceptPageId);

        Assert.That(result, Is.EqualTo(CreationRefusal.None));
    }

    /// <summary>
    /// Once under ancestor without boundary types restricts nothing and asks nothing.
    /// </summary>
    /// <param name="empty">Whether the list is empty instead of absent.</param>
    [Test]
    public void Once_under_ancestor_without_boundary_types([Values] bool empty)
    {
        var restriction = new CreationRestriction
        {
            Mode = CreationMode.OnceUnderAncestor,
            BoundaryTypes = empty ? [] : null,
        };

        Assert.That(this.decision.Decide(restriction, Type, Parent), Is.EqualTo(CreationRefusal.None));
    }

    /// <summary>
    /// A mode this version does not know restricts nothing.
    /// </summary>
    [Test]
    public void An_unknown_mode_restricts_nothing() =>
        Assert.That(this.Decide((CreationMode)99, Parent, null), Is.EqualTo(CreationRefusal.None));

    /// <summary>
    /// Once in CMS: every new page has the same scope, whatever the parent.
    /// </summary>
    /// <param name="parentId">The parent of the new page.</param>
    [Test]
    public void The_scope_of_once_in_cms_is_the_root([Values(Root, Parent)] int parentId) =>
        Assert.That(this.ScopeOf(CreationMode.OnceInCms, parentId), Is.EqualTo(Root));

    /// <summary>
    /// Once under parent: the parent is the scope, also when it is the root.
    /// </summary>
    /// <param name="parentId">The parent of the new page.</param>
    [Test]
    public void The_scope_of_once_under_parent_is_the_parent([Values(Root, Parent)] int parentId) =>
        Assert.That(this.ScopeOf(CreationMode.OnceUnderParent, parentId), Is.EqualTo(parentId));

    /// <summary>
    /// Once under ancestor: the nearest page of a boundary type is the scope; without one there is no scope.
    /// </summary>
    /// <param name="parentId">The parent of the new page.</param>
    /// <param name="boundaryId">The nearest page of a boundary type.</param>
    [TestCase(Parent, Boundary)]
    [TestCase(Parent, null)]
    [TestCase(Root, null)]
    public void The_scope_of_once_under_ancestor_is_the_boundary(int parentId, int? boundaryId)
    {
        this.SetUpBoundary(parentId, boundaryId);

        Assert.That(this.ScopeOf(CreationMode.OnceUnderAncestor, parentId), Is.EqualTo(boundaryId));
    }

    /// <summary>
    /// Once under ancestor without boundary types has no scope and asks nothing.
    /// </summary>
    /// <param name="empty">Whether the list is empty instead of absent.</param>
    [Test]
    public void Once_under_ancestor_without_boundary_types_has_no_scope([Values] bool empty)
    {
        var restriction = new CreationRestriction
        {
            Mode = CreationMode.OnceUnderAncestor,
            BoundaryTypes = empty ? [] : null,
        };

        Assert.That(this.decision.ScopeOf(restriction, Parent), Is.Null);
    }

    /// <summary>
    /// A mode this version does not know has no scope.
    /// </summary>
    [Test]
    public void An_unknown_mode_has_no_scope() =>
        Assert.That(this.ScopeOf((CreationMode)99, Parent), Is.Null);

    /// <summary>
    /// Every mode has its own refusal.
    /// </summary>
    [Test]
    public void Every_mode_has_its_refusal() =>
        Assert.Multiple(() =>
        {
            Assert.That(CreationDecision.RefusalOf(CreationMode.OnceInCms), Is.EqualTo(CreationRefusal.OnceInCms));
            Assert.That(CreationDecision.RefusalOf(CreationMode.OnceUnderParent), Is.EqualTo(CreationRefusal.OnceUnderParent));
            Assert.That(CreationDecision.RefusalOf(CreationMode.OnceUnderAncestor), Is.EqualTo(CreationRefusal.OnceUnderAncestor));
        });

    /// <summary>
    /// A mode this version does not know has no refusal.
    /// </summary>
    [Test]
    public void An_unknown_mode_has_no_refusal() =>
        Assert.That(() => CreationDecision.RefusalOf((CreationMode)99), Throws.TypeOf<ArgumentOutOfRangeException>());

    private static CreationRestriction Restriction(CreationMode mode) => new()
    {
        Mode = mode,
        BoundaryTypes = mode == CreationMode.OnceUnderAncestor ? [BoundaryType] : null,
    };

    private CreationRefusal Decide(CreationMode mode, int parentId, int? exceptPageId) =>
        this.decision.Decide(Restriction(mode), Type, parentId, exceptPageId);

    private int? ScopeOf(CreationMode mode, int parentId) => this.decision.ScopeOf(Restriction(mode), parentId);

    private void SetUpBoundary(int pageId, int? boundaryId) =>
        this.query
            .Setup(q => q.NearestOfTypes(pageId, It.Is<IReadOnlyCollection<Guid>>(keys => keys.SequenceEqual(new[] { BoundaryType }))))
            .Returns(boundaryId);
}
