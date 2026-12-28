// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Conditions;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="ShowWhenContributor"/>.
/// </summary>
[TestFixture]
internal sealed class ShowWhenContributorTests
{
    /// <summary>
    /// A valid rule reaches the content editor with what it needs to evaluate it, next to what was already there.
    /// </summary>
    [Test]
    public void A_valid_rule_is_resolved()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a", "Umbraco.Tags");
        PropertyType property = Add(type, "b");
        var existing = new EffectivePropertyRules();

        EffectiveRules effective = Apply(type, property.Key, Section(trigger.Key, ConditionComparison.Contains, "x"), existing);

        Assert.That(effective.Properties[property.Key], Is.SameAs(existing));
        EffectiveCondition condition = existing.ShowWhen!.Single();
        Assert.Multiple(() =>
        {
            Assert.That(condition.TriggerAlias, Is.EqualTo("a"));
            Assert.That(condition.Kind, Is.EqualTo(TriggerKind.List));
            Assert.That(condition.Comparison, Is.EqualTo(ConditionComparison.Contains));
            Assert.That(condition.Value, Is.EqualTo("x"));
            Assert.That(condition.VariesByCulture, Is.False);
            Assert.That(condition.TriggerVariesByCulture, Is.False);
        });
    }

    /// <summary>
    /// The variation of the property and of the trigger are those they have on the type.
    /// </summary>
    /// <param name="typeVariations">The variation of the type.</param>
    /// <param name="property">The variation of the property.</param>
    /// <param name="trigger">The variation of the trigger.</param>
    /// <param name="propertyVaries">Whether the property is expected to vary.</param>
    /// <param name="triggerVaries">Whether the trigger is expected to vary.</param>
    [TestCase(ContentVariation.Culture, ContentVariation.Nothing, ContentVariation.Nothing, false, false)]
    [TestCase(ContentVariation.Culture, ContentVariation.Culture, ContentVariation.Nothing, true, false)]
    [TestCase(ContentVariation.Culture, ContentVariation.Culture, ContentVariation.Culture, true, true)]
    [TestCase(ContentVariation.Nothing, ContentVariation.Culture, ContentVariation.Culture, false, false)]
    public void The_variations_are_resolved(
        ContentVariation typeVariations,
        ContentVariation property,
        ContentVariation trigger,
        bool propertyVaries,
        bool triggerVaries)
    {
        ContentType type = Type("page", typeVariations);
        PropertyType a = Add(type, "a", variations: trigger);
        PropertyType b = Add(type, "b", variations: property);

        EffectiveCondition condition = Apply(type, b.Key, Section(a.Key)).Properties[b.Key].ShowWhen!.Single();

        Assert.Multiple(() =>
        {
            Assert.That(condition.VariesByCulture, Is.EqualTo(propertyVaries));
            Assert.That(condition.TriggerVariesByCulture, Is.EqualTo(triggerVaries));
        });
    }

    /// <summary>
    /// A mandatory property is shown, whatever its rule says.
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
    public void A_trigger_that_varies_and_a_property_that_does_not_give_no_condition()
    {
        ContentType type = Type("page", ContentVariation.Culture);
        PropertyType trigger = Add(type, "a", variations: ContentVariation.Culture);
        PropertyType property = Add(type, "b");

        AssertNoCondition(type, property.Key, Section(trigger.Key));
    }

    /// <summary>
    /// One condition that cannot be used takes the others of the property with it.
    /// </summary>
    [Test]
    public void One_unusable_condition_leaves_all_out()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        PropertyRules section = Section(trigger.Key);
        section.ShowWhen!.Add(Section(Guid.NewGuid()).ShowWhen![0]);

        AssertNoCondition(type, property.Key, section);
    }

    /// <summary>
    /// A rule of a property that is not on the type is skipped.
    /// </summary>
    [Test]
    public void A_property_that_is_not_on_the_type_is_skipped()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        var gone = Guid.NewGuid();

        EffectiveRules effective = Apply(type, gone, Section(trigger.Key));

        Assert.That(effective.Properties, Is.Empty);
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

        Assert.That(effective.Properties[property.Key].ShowWhen!.Single().TriggerAlias, Is.EqualTo("a"));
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
        section.ShowWhen!.Insert(0, null!);
        RuleCondition?[] before = [.. section.ShowWhen];
        var stored = new Dictionary<Guid, PropertyRules> { [property.Key] = section };
        EffectiveRules effective = Empty(type);

        new ShowWhenContributor().Apply(effective, new(type, [], stored, new Dictionary<Guid, ContainerRules>()));

        Assert.Multiple(() =>
        {
            Assert.That(effective.Properties[property.Key].ShowWhen, Has.Count.EqualTo(1));
            Assert.That(stored.Keys, Is.EqualTo(new[] { property.Key }));
            Assert.That(stored[property.Key], Is.SameAs(section));
            Assert.That(section.ShowWhen, Is.EqualTo(before));
        });
    }

    /// <summary>
    /// A property without a condition gets no entry: a section without one, or with only null entries.
    /// </summary>
    [Test]
    public void A_section_without_conditions_gives_no_entry()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");

        Assert.Multiple(() =>
        {
            Assert.That(Apply(type, property.Key, new PropertyRules()).Properties, Is.Empty);
            Assert.That(Apply(type, property.Key, new PropertyRules { ShowWhen = [null!] }).Properties, Is.Empty);
        });
    }

    private static void AssertNoCondition(ContentType type, Guid property, PropertyRules section) =>
        Assert.That(Apply(type, property, section, new EffectivePropertyRules()).Properties[property].ShowWhen, Is.Null);

    private static PropertyRules Section(
        Guid trigger,
        ConditionComparison comparison = ConditionComparison.IsEmpty,
        string? value = null) =>
        new() { ShowWhen = [new() { Trigger = trigger, Comparison = comparison, Value = value }] };

    private static EffectiveRules Empty(IContentType type) => new(type.Key, new DocumentRules(), [], []);

    private static EffectiveRules Apply(IContentType type, Guid property, PropertyRules section, EffectivePropertyRules? existing = null)
    {
        EffectiveRules effective = Empty(type);
        if (existing is not null)
        {
            effective.Properties[property] = existing;
        }

        new ShowWhenContributor().Apply(
            effective,
            new(type, [], new Dictionary<Guid, PropertyRules> { [property] = section }, new Dictionary<Guid, ContainerRules>()));
        return effective;
    }
}
