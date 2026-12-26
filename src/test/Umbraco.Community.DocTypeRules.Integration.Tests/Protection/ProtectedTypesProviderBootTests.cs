// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Protection;

/// <summary>
/// Tests the registered <see cref="IProtectedTypesProvider"/> on a booted Umbraco.
/// </summary>
[TestFixture]
internal sealed class ProtectedTypesProviderBootTests : DocTypeRulesTestBase
{
    /// <summary>
    /// A rule saved through the store shows in the next answer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_saved_rule_shows_in_the_protected_types()
    {
        IProtectedTypesProvider provider = this.GetRequiredService<IProtectedTypesProvider>();
        var key = Guid.NewGuid();
        Assert.That((await provider.GetAsync(CancellationToken.None)).IsEmpty, Is.True);

        await this.GetRequiredService<IDocTypeRulesStore>()
            .SaveAsync(key, new DocTypeRuleSet { Document = new() { PreventUnpublish = true } }, CancellationToken.None);

        ProtectedTypes types = await provider.GetAsync(CancellationToken.None);
        Assert.That(types.PreventUnpublish, Is.EquivalentTo(new[] { key }));
    }
}
