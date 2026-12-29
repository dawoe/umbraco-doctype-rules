// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="MandatoryWhenWarningProvider"/>.
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenWarningProviderTests
{
    /// <summary>
    /// A rule that works has no warning; nor has a section without conditions or of a property that is gone.
    /// </summary>
    [Test]
    public void A_valid_rule_has_no_warning()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        PropertyType mandatory = Add(type, "c");
        mandatory.Mandatory = true;
        var rules = new DocTypeRuleSet
        {
            Properties = new()
            {
                [property.Key] = new() { MandatoryWhen = [null!, Condition(trigger.Key)] },
                [mandatory.Key] = new() { MandatoryWhen = [null!] },
                [trigger.Key] = new(),
                [Guid.NewGuid()] = new() { MandatoryWhen = [Condition(trigger.Key)] },
            },
        };

        Assert.That(new MandatoryWhenWarningProvider().GetWarnings(rules, type), Is.Empty);
    }

    /// <summary>
    /// The rule of a property that is mandatory in Umbraco is ignored, and that is the one thing said about it.
    /// </summary>
    [Test]
    public void A_mandatory_property_is_warned_about_first()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        property.Mandatory = true;

        AssertWarning(
            type,
            property,
            Condition(Guid.NewGuid()),
            "mandatoryWhen.mandatory",
            "\"Mandatory when\" is ignored: the property is mandatory in Umbraco.");
    }

    /// <summary>
    /// A trigger that is gone.
    /// </summary>
    [Test]
    public void A_missing_trigger_is_warned_about()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");

        AssertWarning(
            type,
            property,
            Condition(Guid.NewGuid()),
            "mandatoryWhen.triggerMissing",
            "\"Mandatory when\" is ignored: the property it depends on no longer exists.");
    }

    /// <summary>
    /// A comparison that no longer fits the trigger's property editor.
    /// </summary>
    [Test]
    public void A_comparison_that_no_longer_fits_is_warned_about()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a", "Umbraco.MediaPicker3");
        PropertyType property = Add(type, "b");

        AssertWarning(
            type,
            property,
            Condition(trigger.Key, ConditionComparison.Contains, "x"),
            "mandatoryWhen.comparison",
            "\"Mandatory when\" is ignored: 'contains' can no longer be used with 'a'. Its property editor changed.");
    }

    /// <summary>
    /// Variations that do not fit share one code; the text names the property that is the cause.
    /// </summary>
    /// <param name="property">The variation of the property.</param>
    /// <param name="trigger">The variation of the trigger.</param>
    /// <param name="reason">The reason in the warning.</param>
    [TestCase(ContentVariation.Nothing, ContentVariation.Culture, "'a' varies by language or segment in a way this property does not.")]
    [TestCase(ContentVariation.Segment, ContentVariation.Nothing, "this property varies by segment.")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Segment, "'a' varies by language or segment in a way this property does not.")]
    public void A_variation_that_does_not_fit_is_warned_about(ContentVariation property, ContentVariation trigger, string reason)
    {
        ContentType type = Type("page", ContentVariation.CultureAndSegment);
        PropertyType a = Add(type, "a", variations: trigger);
        PropertyType b = Add(type, "b", variations: property);

        AssertWarning(
            type,
            b,
            Condition(a.Key),
            "mandatoryWhen.variation",
            $"\"Mandatory when\" is ignored: {reason}");
    }

    /// <summary>
    /// Any other problem gets the message of the check.
    /// </summary>
    [Test]
    public void Another_problem_is_warned_about()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");

        AssertWarning(
            type,
            property,
            Condition(trigger.Key, ConditionComparison.Equals),
            "mandatoryWhen.invalid",
            "Mandatory when on 'b': the comparison needs a value.");
    }

    /// <summary>
    /// A property gets one warning: that of its first problem.
    /// </summary>
    [Test]
    public void A_property_gets_one_warning()
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        var rules = new DocTypeRuleSet
        {
            Properties = new()
            {
                [property.Key] = new()
                {
                    MandatoryWhen = [Condition(trigger.Key), Condition(Guid.NewGuid()), Condition(trigger.Key, ConditionComparison.Equals)],
                },
            },
        };

        Assert.That(
            new MandatoryWhenWarningProvider().GetWarnings(rules, type).Select(w => w.Code),
            Is.EqualTo(new[] { "mandatoryWhen.triggerMissing" }));
    }

    private static RuleCondition Condition(
        Guid trigger,
        ConditionComparison comparison = ConditionComparison.IsEmpty,
        string? value = null) =>
        new() { Trigger = trigger, Comparison = comparison, Value = value };

    private static void AssertWarning(
        IContentType type,
        IPropertyType property,
        RuleCondition condition,
        string code,
        string message)
    {
        var rules = new DocTypeRuleSet { Properties = new() { [property.Key] = new() { MandatoryWhen = [condition] } } };

        Assert.That(
            new MandatoryWhenWarningProvider().GetWarnings(rules, type),
            Is.EqualTo(new[] { new RuleWarning(code, message, PropertyKey: property.Key) }));
    }
}
