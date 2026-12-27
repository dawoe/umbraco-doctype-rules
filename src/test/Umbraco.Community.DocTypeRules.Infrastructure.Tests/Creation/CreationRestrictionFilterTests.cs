// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Creation;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Creation;

/// <summary>
/// Tests for <see cref="CreationRestrictionFilter"/>. The query is a strict mock, so a count or a lookup that is not set
/// up fails the test.
/// </summary>
internal sealed class CreationRestrictionFilterTests
{
    private const int Root = -1;
    private const int ParentId = 1100;
    private const int BoundaryId = 1050;
    private const int MovingId = 1200;

    private static readonly Guid ParentType = Guid.NewGuid();
    private static readonly Guid Parent = Guid.NewGuid();
    private static readonly Guid Moving = Guid.NewGuid();
    private static readonly Guid Boundary = Guid.NewGuid();
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Restricted = Guid.NewGuid();
    private static readonly Guid Last = Guid.NewGuid();

    private Dictionary<Guid, CreationRestriction> restrictions = null!;
    private Mock<ICreationCountQuery> query = null!;
    private Mock<IMovingPageAccessor> movingPage = null!;
    private Mock<ILogger<CreationRestrictionFilter>> logger = null!;
    private CreationRestrictionFilter filter = null!;

    /// <summary>
    /// A new filter for every test, without restrictions and without a moving page.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.restrictions = [];
        this.query = new Mock<ICreationCountQuery>(MockBehavior.Strict);
        this.query.Setup(q => q.FindPage(Parent)).Returns(ParentId);
        this.movingPage = new Mock<IMovingPageAccessor>();
        this.logger = new Mock<ILogger<CreationRestrictionFilter>>();
        var provider = new Mock<ICreationRestrictionsProvider>();
        provider.Setup(p => p.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(this.restrictions);
        this.filter = new CreationRestrictionFilter(
            provider.Object,
            new CreationDecision(this.query.Object),
            this.query.Object,
            this.movingPage.Object,
            this.logger.Object);
    }

    /// <summary>
    /// Without restrictions the sequence itself comes back, not enumerated, and nothing is looked up.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Without_restrictions_the_same_sequence_comes_back()
    {
        IEnumerable<IContentType> atRoot = NotEnumerable<IContentType>();
        IEnumerable<ContentTypeSort> children = NotEnumerable<ContentTypeSort>();

        Assert.That(await this.filter.FilterAllowedAtRootAsync(atRoot), Is.SameAs(atRoot));
        Assert.That(await this.filter.FilterAllowedChildrenAsync(children, ParentType, Parent), Is.SameAs(children));
        this.query.VerifyNoOtherCalls();
        this.movingPage.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A refused type is removed and the others keep their order. At the root the parent is -1.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="count">The number of pages that exist.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task At_the_root_a_refused_type_is_removed(
        [Values(CreationMode.OnceInCms, CreationMode.OnceUnderParent)] CreationMode mode,
        [Values(0, 1)] int count)
    {
        this.Restrict(mode);
        this.query.Setup(q => q.CountInTree(Restricted, null)).Returns(count);
        this.query.Setup(q => q.CountChildren(Root, Restricted, null)).Returns(count);

        IEnumerable<IContentType> result = await this.filter.FilterAllowedAtRootAsync(Types<IContentType>());

        Assert.That(result.Select(t => t.Key), Is.EqualTo(count == 0 ? [Last, Restricted, First] : new[] { Last, First }));
    }

    /// <summary>
    /// A refused type is removed under a parent and the others keep their order.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="count">The number of pages that exist.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Under_a_parent_a_refused_type_is_removed([Values] CreationMode mode, [Values(0, 1)] int count)
    {
        this.Restrict(mode);
        this.query.Setup(q => q.CountInTree(Restricted, null)).Returns(count);
        this.query.Setup(q => q.CountChildren(ParentId, Restricted, null)).Returns(count);
        this.query.Setup(q => q.NearestOfTypes(ParentId, new[] { Boundary })).Returns(BoundaryId);
        this.query.Setup(q => q.CountBelow(BoundaryId, Restricted, null)).Returns(count);

        IEnumerable<ContentTypeSort> result = await this.filter.FilterAllowedChildrenAsync(Children(), ParentType, Parent);

        Assert.That(result.Select(t => t.Key), Is.EqualTo(count == 0 ? [Last, Restricted, First] : new[] { Last, First }));
    }

    /// <summary>
    /// Types without a restriction, such as media types, cost no query and no lookup.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Types_without_a_restriction_are_untouched()
    {
        this.restrictions[Guid.NewGuid()] = new CreationRestriction { Mode = CreationMode.OnceInCms };
        IMediaType[] mediaTypes = Types<IMediaType>();
        ContentTypeSort[] children = Children();

        Assert.That(await this.filter.FilterAllowedAtRootAsync(mediaTypes), Is.EqualTo(mediaTypes));
        Assert.That(await this.filter.FilterAllowedChildrenAsync(children, ParentType, Parent), Is.EqualTo(children));
        this.query.VerifyNoOtherCalls();
        this.movingPage.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Without a parent page only "once in CMS" can be decided. The other modes let the type through: they do not count
    /// at the root instead.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="parentIsGiven">Whether a parent key is given that cannot be resolved, or none at all.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Without_a_known_parent_only_once_in_cms_is_decided([Values] CreationMode mode, [Values] bool parentIsGiven)
    {
        this.Restrict(mode);
        var unknown = Guid.NewGuid();
        this.query.Setup(q => q.FindPage(unknown)).Returns((int?)null);
        this.query.Setup(q => q.CountInTree(Restricted, null)).Returns(1);

        IEnumerable<ContentTypeSort> result =
            await this.filter.FilterAllowedChildrenAsync(Children(), ParentType, parentIsGiven ? unknown : null);

        Assert.That(result.Any(t => t.Key == Restricted), Is.EqualTo(mode != CreationMode.OnceInCms));
    }

    /// <summary>
    /// The page being moved is left out of the count, by its id.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task The_moving_page_is_left_out()
    {
        this.Restrict(CreationMode.OnceUnderParent);
        this.movingPage.SetupGet(m => m.MovingPageKey).Returns(Moving);
        this.query.Setup(q => q.FindPage(Moving)).Returns(MovingId);
        this.query.Setup(q => q.CountChildren(ParentId, Restricted, MovingId)).Returns(0);
        this.query.Setup(q => q.CountChildren(Root, Restricted, MovingId)).Returns(0);

        IEnumerable<ContentTypeSort> children = await this.filter.FilterAllowedChildrenAsync(Children(), ParentType, Parent);
        IEnumerable<IContentType> atRoot = await this.filter.FilterAllowedAtRootAsync(Types<IContentType>());

        Assert.Multiple(() =>
        {
            Assert.That(children.Select(t => t.Key), Does.Contain(Restricted));
            Assert.That(atRoot.Select(t => t.Key), Does.Contain(Restricted));
        });
    }

    /// <summary>
    /// A moving page that does not exist leaves nothing out.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_moving_page_that_does_not_exist_leaves_nothing_out()
    {
        this.Restrict(CreationMode.OnceInCms);
        this.movingPage.SetupGet(m => m.MovingPageKey).Returns(Moving);
        this.query.Setup(q => q.FindPage(Moving)).Returns((int?)null);
        this.query.Setup(q => q.CountInTree(Restricted, null)).Returns(1);

        IEnumerable<ContentTypeSort> result = await this.filter.FilterAllowedChildrenAsync(Children(), ParentType, Parent);

        Assert.That(result.Select(t => t.Key), Is.EqualTo(new[] { Last, First }));
    }

    /// <summary>
    /// A count that fails lets its own type through and is logged. The other types are decided as usual.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_count_lets_only_its_own_type_through()
    {
        var failing = Guid.NewGuid();
        var exception = new InvalidOperationException("Timed out.");
        this.Restrict(CreationMode.OnceInCms);
        this.restrictions[failing] = new CreationRestriction { Mode = CreationMode.OnceInCms };
        this.query.Setup(q => q.CountInTree(failing, null)).Throws(exception);
        this.query.Setup(q => q.CountInTree(Restricted, null)).Returns(1);

        IEnumerable<ContentTypeSort> children =
            await this.filter.FilterAllowedChildrenAsync([new(failing, 4, "failing"), .. Children()], ParentType, Parent);

        Assert.That(children.Select(t => t.Key), Is.EqualTo(new[] { failing, Last, First }));
        this.VerifyErrors(1, failing, exception);

        IContentType failingType = Mock.Of<IContentType>(t => t.Key == failing);
        IEnumerable<IContentType> atRoot = await this.filter.FilterAllowedAtRootAsync([.. Types<IContentType>(), failingType]);

        Assert.That(atRoot.Select(t => t.Key), Is.EqualTo(new[] { Last, First, failing }));
        this.VerifyErrors(2, failing, exception);
    }

    /// <summary>
    /// When the parent or the moving page cannot be looked up, every type is let through and nothing is counted.
    /// </summary>
    /// <param name="failing">The page whose lookup fails.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_lookup_lets_every_type_through([Values("parent", "moving")] string failing)
    {
        var exception = new InvalidOperationException("Timed out.");
        this.Restrict(CreationMode.OnceInCms);
        this.movingPage.SetupGet(m => m.MovingPageKey).Returns(Moving);
        this.query.Setup(q => q.FindPage(failing == "parent" ? Parent : Moving)).Throws(exception);

        IEnumerable<ContentTypeSort> result = await this.filter.FilterAllowedChildrenAsync(Children(), ParentType, Parent);

        Assert.That(result.Select(t => t.Key), Is.EqualTo(new[] { Last, Restricted, First }));
        this.VerifyErrors(1, Restricted, exception);
    }

    /// <summary>
    /// A cancelled count or lookup is not a failure: it ends the operation.
    /// </summary>
    /// <param name="inLookup">Whether the lookup is cancelled, or the count.</param>
    [Test]
    public void Cancellation_is_not_caught([Values] bool inLookup)
    {
        this.Restrict(CreationMode.OnceInCms);
        this.query.Setup(q => q.CountInTree(Restricted, null)).Throws<OperationCanceledException>();
        if (inLookup)
        {
            this.query.Setup(q => q.FindPage(Parent)).Throws<OperationCanceledException>();
        }

        Assert.That(
            () => this.filter.FilterAllowedChildrenAsync(Children(), ParentType, Parent),
            Throws.InstanceOf<OperationCanceledException>());
        this.logger.VerifyNoOtherCalls();
    }

    // Not in the order of the sort order or the keys, so a filter that sorts is noticed.
    private static ContentTypeSort[] Children() =>
        [new(Last, 3, "last"), new(Restricted, 2, "restricted"), new(First, 1, "first")];

    private static T[] Types<T>()
        where T : class, IContentTypeComposition =>
        new[] { Last, Restricted, First }.Select(key => Mock.Of<T>(t => t.Key == key)).ToArray();

    private static IEnumerable<T> NotEnumerable<T>()
    {
        Assert.Fail("The sequence was enumerated.");
        yield break;
    }

    private void VerifyErrors(int times, Guid typeKey, Exception exception) =>
        this.logger.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString()!.Contains(typeKey.ToString())),
                exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Exactly(times));

    private void Restrict(CreationMode mode) =>
        this.restrictions[Restricted] = new CreationRestriction
        {
            Mode = mode,
            BoundaryTypes = mode == CreationMode.OnceUnderAncestor ? [Boundary] : null,
        };
}
