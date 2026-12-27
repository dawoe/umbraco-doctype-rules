// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Creation;

/// <summary>
/// Tests the registered <see cref="ICreationRestrictionsProvider"/> on a booted Umbraco.
/// </summary>
[TestFixture]
internal sealed class CreationRestrictionsProviderBootTests : DocTypeRulesTestBase
{
    /// <summary>
    /// A restriction saved through the store shows in the next answer, next to a row that cannot be read, which
    /// restricts nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_saved_restriction_shows_next_to_a_row_that_cannot_be_read()
    {
        await using (DocTypeRulesDbContext dbContext =
            await this.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync())
        {
            dbContext.Records.Add(new DocTypeRulesRecord { DocumentTypeKey = Guid.NewGuid(), SchemaVersion = 1, Rules = "{not json", Updated = DateTime.UtcNow });
            await dbContext.SaveChangesAsync();
        }

        ICreationRestrictionsProvider provider = this.GetRequiredService<ICreationRestrictionsProvider>();
        Assert.That(await provider.GetAsync(CancellationToken.None), Is.Empty);

        var key = Guid.NewGuid();
        await this.GetRequiredService<IDocTypeRulesStore>().SaveAsync(
            key,
            new DocTypeRuleSet { Document = new() { Creation = new() { Mode = CreationMode.OnceUnderParent } } },
            CancellationToken.None);

        IReadOnlyDictionary<Guid, CreationRestriction> restrictions = await provider.GetAsync(CancellationToken.None);
        Assert.That(restrictions.Keys, Is.EquivalentTo(new[] { key }));
        Assert.That(restrictions[key].Mode, Is.EqualTo(CreationMode.OnceUnderParent));
    }

    /// <summary>
    /// The decision and what it needs are registered.
    /// </summary>
    [Test]
    public void The_decision_is_registered() =>
        Assert.That(this.GetRequiredService<CreationDecision>(), Is.Not.Null);
}
