// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="ConditionResolver"/>.
/// </summary>
[TestFixture]
internal sealed class ConditionResolverTests
{
    /// <summary>
    /// A condition that can be used gets everything needed to evaluate it.
    /// </summary>
    [Test]
    public void A_valid_condition_is_resolved()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a", "Umbraco.Tags");
        PropertyType property = Add(type, "b");

        EffectiveCondition condition = Resolve(type, property, Condition(trigger.Key, ConditionComparison.Contains, "x"))!.Single();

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

        EffectiveCondition condition = Resolve(type, b, Condition(a.Key))!.Single();

        Assert.Multiple(() =>
        {
            Assert.That(condition.VariesByCulture, Is.EqualTo(propertyVaries));
            Assert.That(condition.TriggerVariesByCulture, Is.EqualTo(triggerVaries));
        });
    }

    /// <summary>
    /// A trigger that is not among the properties cannot be resolved.
    /// </summary>
    [Test]
    public void A_missing_trigger_gives_nothing()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");

        Assert.That(Resolve(type, property, Condition(Guid.NewGuid())), Is.Null);
    }

    /// <summary>
    /// A comparison that no longer fits the trigger's property editor cannot be resolved.
    /// </summary>
    [Test]
    public void A_comparison_that_no_longer_fits_gives_nothing()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a", "Umbraco.MediaPicker3");
        PropertyType property = Add(type, "b");

        Assert.That(Resolve(type, property, Condition(trigger.Key, ConditionComparison.Contains, "x")), Is.Null);
    }

    /// <summary>
    /// A trigger that varies by language has no single value for an invariant property.
    /// </summary>
    [Test]
    public void A_trigger_that_varies_and_a_property_that_does_not_give_nothing()
    {
        ContentType type = Type("page", ContentVariation.Culture);
        PropertyType trigger = Add(type, "a", variations: ContentVariation.Culture);
        PropertyType property = Add(type, "b");

        Assert.That(Resolve(type, property, Condition(trigger.Key)), Is.Null);
    }

    /// <summary>
    /// One condition that cannot be used takes the others with it, wherever it is in the list.
    /// </summary>
    /// <param name="unusableFirst">Whether the condition that cannot be used comes first.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void One_unusable_condition_of_two_gives_nothing(bool unusableFirst)
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        RuleCondition usable = Condition(trigger.Key);
        RuleCondition unusable = Condition(Guid.NewGuid());

        Assert.That(Resolve(type, property, unusableFirst ? [unusable, usable] : [usable, unusable]), Is.Null);
    }

    /// <summary>
    /// Several usable conditions are all resolved, in their order.
    /// </summary>
    [Test]
    public void Usable_conditions_keep_their_order()
    {
        ContentType type = Type("page");
        PropertyType first = Add(type, "a");
        PropertyType second = Add(type, "c");
        PropertyType property = Add(type, "b");

        Assert.That(
            Resolve(type, property, Condition(second.Key), Condition(first.Key))!.Select(c => c.TriggerAlias),
            Is.EqualTo(new[] { "c", "a" }));
    }

    private static RuleCondition Condition(
        Guid trigger,
        ConditionComparison comparison = ConditionComparison.IsEmpty,
        string? value = null) =>
        new() { Trigger = trigger, Comparison = comparison, Value = value };

    private static List<EffectiveCondition>? Resolve(IContentType type, IPropertyType property, params RuleCondition[] conditions) =>
        ConditionResolver.Resolve(type, property, conditions, type.CompositionPropertyTypes.ToDictionary(p => p.Key));
}
