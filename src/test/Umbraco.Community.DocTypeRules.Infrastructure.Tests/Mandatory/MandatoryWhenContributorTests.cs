// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Conditions;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="MandatoryWhenContributor"/>.
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenContributorTests
{
    /// <summary>
    /// A valid rule is resolved into the entry that is already there.
    /// </summary>
    [Test]
    public void A_valid_rule_is_resolved()
    {
        ContentType type = Type("page", ContentVariation.Culture);
        PropertyType trigger = Add(type, "a", "Umbraco.Tags", ContentVariation.Culture);
        PropertyType property = Add(type, "b", variations: ContentVariation.Culture);
        var existing = new EffectivePropertyRules();

        EffectiveRules effective = Apply(type, property.Key, Section(trigger.Key, ConditionComparison.Contains, "x"), existing);

        Assert.That(effective.Properties[property.Key], Is.SameAs(existing));
        EffectiveCondition condition = existing.MandatoryWhen!.Single();
        Assert.Multiple(() =>
        {
            Assert.That(condition.TriggerAlias, Is.EqualTo("a"));
            Assert.That(condition.Kind, Is.EqualTo(TriggerKind.List));
            Assert.That(condition.Comparison, Is.EqualTo(ConditionComparison.Contains));
            Assert.That(condition.Value, Is.EqualTo("x"));
            Assert.That(condition.VariesByCulture, Is.True);
            Assert.That(condition.TriggerVariesByCulture, Is.True);
            Assert.That(existing.ShowWhen, Is.Null);
        });
    }

    /// <summary>
    /// A property that is mandatory in Umbraco needs no rule.
    /// </summary>
    [Test]
    public void A_mandatory_property_gets_no_condition()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        property.Mandatory = true;

        AssertNoCondition(type, property.Key, Section(trigger.Key));
    }

    /// <summary>
    /// A condition on a property that is gone is left out.
    /// </summary>
    [Test]
    public void A_missing_trigger_gives_no_condition()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");

        AssertNoCondition(type, property.Key, Section(Guid.NewGuid()));
    }

    /// <summary>
    /// A comparison that no longer fits the trigger's property editor is left out.
    /// </summary>
    [Test]
    public void A_comparison_that_no_longer_fits_gives_no_condition()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a", "Umbraco.MediaPicker3");
        PropertyType property = Add(type, "b");

        AssertNoCondition(type, property.Key, Section(trigger.Key, ConditionComparison.Contains, "x"));
    }

    /// <summary>
    /// A trigger that started to vary by language has no single value for an invariant property.
    /// </summary>
    [Test]
    public void A_trigger_that_started_to_vary_gives_no_condition()
    {
        ContentType type = Type("page", ContentVariation.Culture);
        PropertyType trigger = Add(type, "a", variations: ContentVariation.Culture);
        PropertyType property = Add(type, "b");

        AssertNoCondition(type, property.Key, Section(trigger.Key));
    }

    /// <summary>
    /// No entry is added for a property that is not on the type, or for a section without a condition.
    /// </summary>
    [Test]
    public void Nothing_to_resolve_gives_no_entry()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");

        Assert.Multiple(() =>
        {
            Assert.That(Apply(type, Guid.NewGuid(), Section(trigger.Key)).Properties, Is.Empty);
            Assert.That(Apply(type, property.Key, new PropertyRules()).Properties, Is.Empty);
            Assert.That(Apply(type, property.Key, new PropertyRules { MandatoryWhen = [null!] }).Properties, Is.Empty);
        });
    }

    /// <summary>
    /// A rule of a property of a composition applies to the type that uses it, and gets an entry when there is none.
    /// </summary>
    [Test]
    public void A_rule_of_a_composition_applies_to_the_type_that_uses_it()
    {
        ContentType composition = Type("seo");
        PropertyType trigger = Add(composition, "a");
        PropertyType property = Add(composition, "b");
        ContentType type = Type("page");
        Assert.That(type.AddContentType(composition), Is.True);

        EffectiveRules effective = Apply(type, property.Key, Section(trigger.Key));

        Assert.That(effective.Properties[property.Key].MandatoryWhen!.Single().TriggerAlias, Is.EqualTo("a"));
    }

    /// <summary>
    /// A property can have both rules: it is mandatory only while it is shown. The order of the contributors does not matter.
    /// </summary>
    /// <param name="showWhenFirst">Whether the contributor of "show only when" runs first.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void A_property_can_have_both_rules(bool showWhenFirst)
    {
        ContentType type = Type("page");
        PropertyType shows = Add(type, "a");
        PropertyType requires = Add(type, "c");
        PropertyType property = Add(type, "b");
        PropertyRules section = Section(requires.Key);
        section.ShowWhen = Section(shows.Key).MandatoryWhen;
        EffectiveRules effective = Empty(type);
        IEffectiveRulesContributor[] contributors = showWhenFirst
            ? [new ShowWhenContributor(), new MandatoryWhenContributor()]
            : [new MandatoryWhenContributor(), new ShowWhenContributor()];

        foreach (IEffectiveRulesContributor contributor in contributors)
        {
            contributor.Apply(effective, Context(type, property.Key, section));
        }

        EffectivePropertyRules rules = effective.Properties[property.Key];
        Assert.Multiple(() =>
        {
            Assert.That(rules.ShowWhen!.Single().TriggerAlias, Is.EqualTo("a"));
            Assert.That(rules.MandatoryWhen!.Single().TriggerAlias, Is.EqualTo("c"));
        });
    }

    /// <summary>
    /// The stored rules are shared between the document types of one request, so they are only read.
    /// </summary>
    [Test]
    public void The_stored_rules_are_not_changed()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        PropertyRules section = Section(trigger.Key);
        section.MandatoryWhen!.Insert(0, null!);
        List<RuleCondition> conditions = section.MandatoryWhen;
        RuleCondition?[] before = [.. conditions];
        EffectiveRulesContext context = Context(type, property.Key, section);
        EffectiveRules effective = Empty(type);

        new MandatoryWhenContributor().Apply(effective, context);

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[property.Key].MandatoryWhen, Has.Count.EqualTo(1));
            Assert.That(context.Properties[property.Key], Is.SameAs(section));
            Assert.That(section.MandatoryWhen, Is.SameAs(conditions));
            Assert.That(conditions, Is.EqualTo(before));
        });
    }

    private static void AssertNoCondition(ContentType type, Guid property, PropertyRules section) =>
        Assert.That(Apply(type, property, section, new EffectivePropertyRules()).Properties[property].MandatoryWhen, Is.Null);

    private static PropertyRules Section(
        Guid trigger,
        ConditionComparison comparison = ConditionComparison.IsEmpty,
        string? value = null) =>
        new() { MandatoryWhen = [new() { Trigger = trigger, Comparison = comparison, Value = value }] };

    private static EffectiveRules Empty(IContentType type) => new(type.Key, new DocumentRules(), [], []);

    private static EffectiveRulesContext Context(IContentType type, Guid property, PropertyRules section) =>
        new(type, [], new Dictionary<Guid, PropertyRules> { [property] = section }, new Dictionary<Guid, ContainerRules>());

    private static EffectiveRules Apply(IContentType type, Guid property, PropertyRules section, EffectivePropertyRules? existing = null)
    {
        EffectiveRules effective = Empty(type);
        if (existing is not null)
        {
            effective.Properties[property] = existing;
        }

        new MandatoryWhenContributor().Apply(effective, Context(type, property, section));
        return effective;
    }
}
