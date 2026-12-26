// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Tests;

/// <summary>
/// Tests for <see cref="RuleModelMapper"/>.
/// </summary>
[TestFixture]
internal sealed class RuleModelMapperTests
{
    /// <summary>
    /// The prevent rules are kept from request to response and in the effective rules, next to unknown members.
    /// </summary>
    /// <param name="preventUnpublish">Whether unpublishing is prevented.</param>
    /// <param name="preventDelete">Whether deleting is prevented.</param>
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void Prevent_rules_map_in_both_directions(bool preventUnpublish, bool preventDelete)
    {
        var extra = new Dictionary<string, JsonElement> { ["futureRule"] = JsonSerializer.SerializeToElement(true) };
        var model = new RuleSetModel
        {
            Document = new DocumentRulesModel { PreventUnpublish = preventUnpublish, PreventDelete = preventDelete, Extra = extra },
        };

        DocTypeRuleSet rules = RuleModelMapper.ToRules(model);
        DocumentRulesModel response = RuleModelMapper.ToResponse(rules, []).Rules.Document;
        DocumentRulesModel effective = RuleModelMapper.ToModel(new EffectiveRules(
            Guid.NewGuid(),
            rules.Document,
            new Dictionary<Guid, PropertyRules>(),
            new Dictionary<Guid, ContainerRules>())).Document;

        Assert.Multiple(() =>
        {
            Assert.That(rules.Document.PreventUnpublish, Is.EqualTo(preventUnpublish));
            Assert.That(rules.Document.PreventDelete, Is.EqualTo(preventDelete));
            Assert.That(rules.Document.Extra, Is.SameAs(extra));
            foreach (DocumentRulesModel mapped in new[] { response, effective })
            {
                Assert.That(mapped.PreventUnpublish, Is.EqualTo(preventUnpublish));
                Assert.That(mapped.PreventDelete, Is.EqualTo(preventDelete));
                Assert.That(mapped.Extra, Is.SameAs(extra));
            }
        });
    }
}
