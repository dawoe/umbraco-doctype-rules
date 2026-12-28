// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Conditions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="ShowWhenCycles"/>.
/// </summary>
[TestFixture]
internal sealed class ShowWhenCyclesTests
{
    private static readonly Guid A = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = new("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = new("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid D = new("00000000-0000-0000-0000-00000000000d");

    /// <summary>
    /// Without edges there is no cycle.
    /// </summary>
    [Test]
    public void No_edges_have_no_cycle() => Assert.That(ShowWhenCycles.Find([A], Edges()), Is.Null);

    /// <summary>
    /// A chain is not a cycle.
    /// </summary>
    [Test]
    public void A_chain_has_no_cycle() => Assert.That(ShowWhenCycles.Find([A, B], Edges((A, B))), Is.Null);

    /// <summary>
    /// Two ways to the same property are not a cycle.
    /// </summary>
    [Test]
    public void A_shared_trigger_is_no_cycle()
    {
        var edges = new Dictionary<Guid, IReadOnlyList<Guid>> { [A] = [B, C], [B] = [D], [C] = [D] };

        Assert.That(ShowWhenCycles.Find([A], edges), Is.Null);
    }

    /// <summary>
    /// Two properties that depend on each other.
    /// </summary>
    [Test]
    public void Two_properties_can_make_a_cycle() =>
        Assert.That(ShowWhenCycles.Find([A], Edges((A, B), (B, A))), Is.EqualTo(new[] { A, B, A }));

    /// <summary>
    /// A longer cycle.
    /// </summary>
    [Test]
    public void Three_properties_can_make_a_cycle() =>
        Assert.That(ShowWhenCycles.Find([A], Edges((A, B), (B, C), (C, A))), Is.EqualTo(new[] { A, B, C, A }));

    /// <summary>
    /// The path leading to a cycle is not part of it.
    /// </summary>
    [Test]
    public void The_way_into_a_cycle_is_left_out() =>
        Assert.That(ShowWhenCycles.Find([A], Edges((A, B), (B, C), (C, B))), Is.EqualTo(new[] { B, C, B }));

    /// <summary>
    /// Only what can be reached from the given properties counts.
    /// </summary>
    [Test]
    public void A_cycle_that_cannot_be_reached_is_ignored() =>
        Assert.That(ShowWhenCycles.Find([A], Edges((B, C), (C, B))), Is.Null);

    /// <summary>
    /// A property that depends on itself.
    /// </summary>
    [Test]
    public void A_self_edge_is_a_cycle() => Assert.That(ShowWhenCycles.Find([A], Edges((A, A))), Is.EqualTo(new[] { A, A }));

    private static Dictionary<Guid, IReadOnlyList<Guid>> Edges(params (Guid From, Guid To)[] edges) =>
        edges.ToDictionary(edge => edge.From, edge => (IReadOnlyList<Guid>)[edge.To]);
}
