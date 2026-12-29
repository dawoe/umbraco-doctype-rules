// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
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
            [],
            [])).Document;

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

    /// <summary>
    /// The hide rules are kept from request to response and in the effective rules, and switch no other rule on.
    /// </summary>
    /// <param name="hidePreview">Whether the preview button is hidden.</param>
    /// <param name="hideLinks">Whether the links box is hidden.</param>
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void Hide_rules_map_in_both_directions(bool hidePreview, bool hideLinks)
    {
        var model = new RuleSetModel
        {
            Document = new DocumentRulesModel { HidePreview = hidePreview, HideLinks = hideLinks },
        };

        DocTypeRuleSet rules = RuleModelMapper.ToRules(model);
        DocumentRulesModel response = RuleModelMapper.ToResponse(rules, []).Rules.Document;
        DocumentRulesModel effective = RuleModelMapper.ToModel(new EffectiveRules(
            Guid.NewGuid(),
            rules.Document,
            [],
            [])).Document;

        Assert.Multiple(() =>
        {
            Assert.That(rules.Document.HidePreview, Is.EqualTo(hidePreview));
            Assert.That(rules.Document.HideLinks, Is.EqualTo(hideLinks));
            Assert.That(rules.Document.PreventUnpublish, Is.False);
            Assert.That(rules.Document.PreventDelete, Is.False);
            foreach (DocumentRulesModel mapped in new[] { response, effective })
            {
                Assert.That(mapped.HidePreview, Is.EqualTo(hidePreview));
                Assert.That(mapped.HideLinks, Is.EqualTo(hideLinks));
                Assert.That(mapped.PreventUnpublish, Is.False);
                Assert.That(mapped.PreventDelete, Is.False);
            }
        });
    }

    /// <summary>
    /// A creation restriction is kept from request to response and in the effective rules; none stays none.
    /// </summary>
    /// <param name="mode">The mode, or -1 for no restriction.</param>
    /// <param name="hasBoundaryType">Whether a boundary document type is set.</param>
    [TestCase(-1, false)]
    [TestCase(0, false)]
    [TestCase(1, false)]
    [TestCase(2, true)]
    public void Creation_maps_in_both_directions(int mode, bool hasBoundaryType)
    {
        List<Guid>? boundaryTypes = hasBoundaryType ? [Guid.NewGuid()] : null;
        var model = new RuleSetModel
        {
            Document = new DocumentRulesModel
            {
                Creation = mode < 0 ? null : new CreationRestrictionModel { Mode = (CreationMode)mode, BoundaryTypes = boundaryTypes },
            },
        };

        DocTypeRuleSet rules = RuleModelMapper.ToRules(model);
        DocumentRulesModel response = RuleModelMapper.ToResponse(rules, []).Rules.Document;
        DocumentRulesModel effective = RuleModelMapper.ToModel(new EffectiveRules(
            Guid.NewGuid(),
            rules.Document,
            [],
            [])).Document;

        Assert.Multiple(() =>
        {
            if (mode < 0)
            {
                Assert.That(rules.Document.Creation, Is.Null);
                Assert.That(response.Creation, Is.Null);
                Assert.That(effective.Creation, Is.Null);
                return;
            }

            Assert.That(rules.Document.Creation!.Mode, Is.EqualTo((CreationMode)mode));
            Assert.That(rules.Document.Creation.BoundaryTypes, Is.EqualTo(boundaryTypes));
            foreach (DocumentRulesModel mapped in new[] { response, effective })
            {
                Assert.That(mapped.Creation!.Mode, Is.EqualTo((CreationMode)mode));
                Assert.That(mapped.Creation.BoundaryTypes, Is.EqualTo(boundaryTypes));
            }
        });
    }

    /// <summary>
    /// What a property cannot do and the members this version does not know are kept in the effective model.
    /// </summary>
    [Test]
    public void CanHide_and_unknown_members_map_to_the_effective_model()
    {
        var extra = new Dictionary<string, JsonElement> { ["futureRule"] = JsonSerializer.SerializeToElement(true) };
        var mandatory = Guid.NewGuid();
        var optional = Guid.NewGuid();
        var container = Guid.NewGuid();
        var rules = new EffectiveRules(
            Guid.NewGuid(),
            new DocumentRules(),
            new() { [mandatory] = new() { CanHide = false, Extra = extra }, [optional] = new() { Extra = extra } },
            new() { [container] = new() { Extra = extra } });

        EffectiveRulesModel model = RuleModelMapper.ToModel(rules);

        Assert.Multiple(() =>
        {
            Assert.That(JsonSerializer.Serialize(model.Properties[mandatory]), Is.EqualTo("""{"CanHide":false,"futureRule":true}"""));
            Assert.That(JsonSerializer.Serialize(model.Properties[optional]), Is.EqualTo("""{"futureRule":true}"""));
            Assert.That(JsonSerializer.Serialize(model.Containers[container]), Is.EqualTo("""{"futureRule":true}"""));
        });
    }

    /// <summary>
    /// What is hidden and read-only is carried to the effective model, and left out when off.
    /// </summary>
    [Test]
    public void Hidden_and_read_only_map_to_the_effective_model()
    {
        var on = Guid.NewGuid();
        var off = Guid.NewGuid();
        var rules = new EffectiveRules(
            Guid.NewGuid(),
            new DocumentRules(),
            new() { [on] = new() { Hidden = true, ReadOnly = true }, [off] = new() },
            new() { [on] = new() { Hidden = true }, [off] = new() });

        EffectiveRulesModel model = RuleModelMapper.ToModel(rules);

        Assert.Multiple(() =>
        {
            Assert.That(JsonSerializer.Serialize(model.Properties[on]), Is.EqualTo("""{"Hidden":true,"ReadOnly":true}"""));
            Assert.That(JsonSerializer.Serialize(model.Containers[on]), Is.EqualTo("""{"Hidden":true}"""));
            Assert.That(JsonSerializer.Serialize(model.Properties[off]), Is.EqualTo("{}"));
            Assert.That(JsonSerializer.Serialize(model.Containers[off]), Is.EqualTo("{}"));
        });
    }

    /// <summary>
    /// The user group lists are kept from request to response.
    /// </summary>
    [Test]
    public void User_group_lists_map_in_both_directions()
    {
        var property = Guid.NewGuid();
        var container = Guid.NewGuid();
        List<string> hide = ["editor"];
        List<string> readOnly = ["writer"];
        List<string> containerHide = ["translator"];
        var model = new RuleSetModel
        {
            Properties = { [property] = new() { HideForGroups = hide, ReadOnlyForGroups = readOnly } },
            Containers = { [container] = new() { HideForGroups = containerHide } },
        };

        DocTypeRuleSet rules = RuleModelMapper.ToRules(model);
        RuleSetModel response = RuleModelMapper.ToResponse(rules, []).Rules;

        Assert.Multiple(() =>
        {
            Assert.That(rules.Properties[property].HideForGroups, Is.EqualTo(hide));
            Assert.That(rules.Properties[property].ReadOnlyForGroups, Is.EqualTo(readOnly));
            Assert.That(rules.Containers[container].HideForGroups, Is.EqualTo(containerHide));
            Assert.That(response.Properties[property].HideForGroups, Is.EqualTo(hide));
            Assert.That(response.Properties[property].ReadOnlyForGroups, Is.EqualTo(readOnly));
            Assert.That(response.Containers[container].HideForGroups, Is.EqualTo(containerHide));
        });
    }

    /// <summary>
    /// A warning keeps the property or the container it is about.
    /// </summary>
    [Test]
    public void Container_key_maps()
    {
        var property = Guid.NewGuid();
        var container = Guid.NewGuid();

        IReadOnlyList<RuleWarningModel> warnings = RuleModelMapper.ToResponse(
            new DocTypeRuleSet(),
            [new("one", "One.", PropertyKey: property), new("two", "Two.", ContainerKey: container)]).Warnings;

        Assert.That(
            warnings.Select(w => (w.Code, w.Message, w.PropertyKey, w.ContainerKey)),
            Is.EqualTo(new (string, string, Guid?, Guid?)[] { ("one", "One.", property, null), ("two", "Two.", null, container) }));
    }

    /// <summary>
    /// The conditions of a property are kept from request to response; none stays none.
    /// </summary>
    /// <param name="hasConditions">Whether the property has conditions.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void ShowWhen_maps_in_both_directions(bool hasConditions)
    {
        var property = Guid.NewGuid();
        var trigger = Guid.NewGuid();
        List<RuleConditionModel>? showWhen = hasConditions
            ?
            [
                new() { Trigger = trigger, Comparison = ConditionComparison.NotContains, Value = "abc" },
                new() { Trigger = trigger, Comparison = ConditionComparison.IsNotEmpty },
            ]
            : null;
        var model = new RuleSetModel { Properties = new() { [property] = new() { ShowWhen = showWhen } } };

        DocTypeRuleSet rules = RuleModelMapper.ToRules(model);
        PropertyRulesModel response = RuleModelMapper.ToResponse(rules, []).Rules.Properties[property];

        (Guid, ConditionComparison, string?)[]? expected = hasConditions
            ? [(trigger, ConditionComparison.NotContains, "abc"), (trigger, ConditionComparison.IsNotEmpty, null)]
            : null;
        Assert.Multiple(() =>
        {
            Assert.That(rules.Properties[property].ShowWhen?.Select(c => (c.Trigger, c.Comparison, c.Value)), Is.EqualTo(expected));
            Assert.That(response.ShowWhen?.Select(c => (c.Trigger, c.Comparison, c.Value)), Is.EqualTo(expected));
        });
    }

    /// <summary>
    /// A null entry in the conditions of a property is dropped in both directions; the list stays a list.
    /// </summary>
    /// <param name="hasCondition">Whether the list also holds a condition.</param>
    [TestCase(false)]
    [TestCase(true)]
    public void Null_conditions_are_dropped(bool hasCondition)
    {
        var property = Guid.NewGuid();
        var trigger = Guid.NewGuid();
        List<RuleConditionModel> showWhen = [null!];
        List<RuleCondition> stored = [null!];
        if (hasCondition)
        {
            showWhen.Add(new() { Trigger = trigger, Comparison = ConditionComparison.Equals, Value = "abc" });
            stored.Add(new() { Trigger = trigger, Comparison = ConditionComparison.Equals, Value = "abc" });
        }

        var model = new RuleSetModel { Properties = new() { [property] = new() { ShowWhen = showWhen } } };
        var set = new DocTypeRuleSet { Properties = new() { [property] = new() { ShowWhen = stored } } };

        DocTypeRuleSet rules = RuleModelMapper.ToRules(model);
        PropertyRulesModel response = RuleModelMapper.ToResponse(set, []).Rules.Properties[property];

        (Guid, ConditionComparison, string?)[] expected = hasCondition ? [(trigger, ConditionComparison.Equals, "abc")] : [];
        Assert.Multiple(() =>
        {
            Assert.That(rules.Properties[property].ShowWhen?.Select(c => (c.Trigger, c.Comparison, c.Value)), Is.EqualTo(expected));
            Assert.That(response.ShowWhen?.Select(c => (c.Trigger, c.Comparison, c.Value)), Is.EqualTo(expected));
        });
    }

    /// <summary>
    /// The conditions that make a property mandatory are kept from request to response, without null entries, and stay
    /// apart from the ones that show it; none stays none.
    /// </summary>
    /// <param name="hasConditions">Whether the property has conditions.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void MandatoryWhen_maps_in_both_directions(bool hasConditions)
    {
        var property = Guid.NewGuid();
        var trigger = Guid.NewGuid();
        List<RuleConditionModel>? sent = hasConditions
            ? [null!, new() { Trigger = trigger, Comparison = ConditionComparison.NotContains, Value = "abc" }]
            : null;
        List<RuleCondition>? stored = hasConditions
            ? [null!, new() { Trigger = trigger, Comparison = ConditionComparison.NotContains, Value = "abc" }]
            : null;
        var model = new RuleSetModel { Properties = new() { [property] = new() { MandatoryWhen = sent } } };
        var set = new DocTypeRuleSet { Properties = new() { [property] = new() { MandatoryWhen = stored } } };

        PropertyRules rules = RuleModelMapper.ToRules(model).Properties[property];
        PropertyRulesModel response = RuleModelMapper.ToResponse(set, []).Rules.Properties[property];

        (Guid, ConditionComparison, string?)[]? expected = hasConditions ? [(trigger, ConditionComparison.NotContains, "abc")] : null;
        Assert.Multiple(() =>
        {
            Assert.That(rules.MandatoryWhen?.Select(c => (c.Trigger, c.Comparison, c.Value)), Is.EqualTo(expected));
            Assert.That(response.MandatoryWhen?.Select(c => (c.Trigger, c.Comparison, c.Value)), Is.EqualTo(expected));
            Assert.That(rules.ShowWhen, Is.Null);
            Assert.That(response.ShowWhen, Is.Null);
        });
    }

    /// <summary>
    /// The resolved conditions of the effective rules map member for member; none stays none.
    /// </summary>
    [Test]
    public void Effective_ShowWhen_maps_member_for_member()
    {
        var conditional = Guid.NewGuid();
        var plain = Guid.NewGuid();
        var rules = new EffectiveRules(
            Guid.NewGuid(),
            new DocumentRules(),
            new()
            {
                [conditional] = new()
                {
                    ShowWhen =
                    [
                        new()
                        {
                            TriggerAlias = "a",
                            Kind = TriggerKind.Number,
                            Comparison = ConditionComparison.NotEquals,
                            Value = "1",
                            VariesByCulture = true,
                        },
                        new()
                        {
                            TriggerAlias = "b",
                            Kind = TriggerKind.Other,
                            Comparison = ConditionComparison.IsEmpty,
                            TriggerVariesByCulture = true,
                        },
                    ],
                },
                [plain] = new(),
            },
            []);

        EffectiveRulesModel model = RuleModelMapper.ToModel(rules);

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Multiple(() =>
        {
            Assert.That(
                JsonSerializer.Serialize(model.Properties[conditional], web),
                Is.EqualTo(
                    """{"showWhen":[{"triggerAlias":"a","kind":"number","comparison":"notEquals","value":"1","variesByCulture":true},"""
                    + """{"triggerAlias":"b","kind":"other","comparison":"isEmpty","triggerVariesByCulture":true}]}"""));
            Assert.That(model.Properties[plain].ShowWhen, Is.Null);
        });
    }

    /// <summary>
    /// The resolved conditions that make a property mandatory map member for member, apart from the ones that show it.
    /// </summary>
    [Test]
    public void Effective_MandatoryWhen_maps_member_for_member()
    {
        var conditional = Guid.NewGuid();
        var plain = Guid.NewGuid();
        var rules = new EffectiveRules(
            Guid.NewGuid(),
            new DocumentRules(),
            new()
            {
                [conditional] = new()
                {
                    MandatoryWhen =
                    [
                        new()
                        {
                            TriggerAlias = "a",
                            Kind = TriggerKind.Number,
                            Comparison = ConditionComparison.NotEquals,
                            Value = "1",
                            VariesByCulture = true,
                            TriggerVariesByCulture = true,
                        },
                    ],
                },
                [plain] = new(),
            },
            []);

        EffectiveRulesModel model = RuleModelMapper.ToModel(rules);

        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Multiple(() =>
        {
            Assert.That(
                JsonSerializer.Serialize(model.Properties[conditional], web),
                Is.EqualTo(
                    """{"mandatoryWhen":[{"triggerAlias":"a","kind":"number","comparison":"notEquals","value":"1","variesByCulture":true"""
                    + ""","triggerVariesByCulture":true}]}"""));
            Assert.That(JsonSerializer.Serialize(model.Properties[plain], web), Is.EqualTo("{}"));
        });
    }
}
