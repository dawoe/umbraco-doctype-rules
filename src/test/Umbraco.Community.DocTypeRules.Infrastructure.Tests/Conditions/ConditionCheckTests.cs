// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="ConditionCheck"/>.
/// </summary>
[TestFixture]
internal sealed class ConditionCheckTests
{
    private const string Rule = "Show only when";

    private static readonly DefaultShortStringHelper ShortStringHelper = new(Options.Create(new RequestHandlerSettings()));

    /// <summary>
    /// A condition that fits has no problem.
    /// </summary>
    /// <param name="editor">The property editor of the trigger.</param>
    /// <param name="comparison">The comparison.</param>
    /// <param name="value">The value.</param>
    [TestCase("Umbraco.TextBox", 0, "x")]
    [TestCase("Umbraco.TextBox", 4, null)]
    [TestCase("Umbraco.TrueFalse", 0, "true")]
    [TestCase("Umbraco.TrueFalse", 0, "false")]
    [TestCase("Umbraco.Integer", 0, "-1.5")]
    [TestCase("Umbraco.Tags", 2, "x")]
    public void A_fitting_condition_has_no_problem(string editor, int comparison, string? value) =>
        AssertProblem(ConditionProblem.None, editor, (ConditionComparison)comparison, value);

    /// <summary>
    /// The comparison has to fit the kind of the trigger.
    /// </summary>
    [Test]
    public void A_comparison_of_another_kind_is_not_allowed() =>
        AssertProblem(ConditionProblem.ComparisonNotAllowed, "Umbraco.TextBox", ConditionComparison.Contains, "x");

    /// <summary>
    /// A comparison that compares with a value needs one.
    /// </summary>
    /// <param name="value">The value.</param>
    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public void A_missing_value_is_a_problem(string? value) =>
        AssertProblem(ConditionProblem.ValueMissing, "Umbraco.TextBox", ConditionComparison.Equals, value);

    /// <summary>
    /// A comparison about emptiness takes no value.
    /// </summary>
    [Test]
    public void A_value_that_is_not_expected_is_a_problem() =>
        AssertProblem(ConditionProblem.ValueNotExpected, "Umbraco.TextBox", ConditionComparison.IsEmpty, "x");

    /// <summary>
    /// A number is read like the evaluator reads it.
    /// </summary>
    /// <param name="value">The value.</param>
    [TestCase("many")]
    [TestCase("1,5")]
    public void A_value_that_is_not_a_number_is_a_problem(string value) =>
        AssertProblem(ConditionProblem.ValueNotANumber, "Umbraco.Decimal", ConditionComparison.Equals, value);

    /// <summary>
    /// A toggle is compared with true or false only.
    /// </summary>
    /// <param name="value">The value.</param>
    [TestCase("yes")]
    [TestCase("True")]
    public void A_value_that_is_not_a_boolean_is_a_problem(string value) =>
        AssertProblem(ConditionProblem.ValueNotABoolean, "Umbraco.TrueFalse", ConditionComparison.Equals, value);

    /// <summary>
    /// A trigger that is not on the type is missing.
    /// </summary>
    [Test]
    public void A_trigger_that_does_not_exist_is_missing()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");

        ConditionProblem problem = ConditionCheck.Check(type, property, Condition(Guid.NewGuid()));

        Assert.That(problem, Is.EqualTo(ConditionProblem.TriggerMissing));
    }

    /// <summary>
    /// A property cannot depend on itself.
    /// </summary>
    [Test]
    public void A_property_cannot_be_its_own_trigger()
    {
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");

        ConditionProblem problem = ConditionCheck.Check(type, property, Condition(property.Key));

        Assert.That(problem, Is.EqualTo(ConditionProblem.TriggerIsProperty));
    }

    /// <summary>
    /// A trigger on a composition is found.
    /// </summary>
    [Test]
    public void A_trigger_on_a_composition_is_found()
    {
        ContentType composition = Type("seo");
        PropertyType trigger = Add(composition, "a");
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        Assert.That(type.AddContentType(composition), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(ConditionCheck.FindTrigger(type, Condition(trigger.Key))?.Key, Is.EqualTo(trigger.Key));
            Assert.That(ConditionCheck.Check(type, property, Condition(trigger.Key)), Is.EqualTo(ConditionProblem.None));
        });
    }

    /// <summary>
    /// The variations of the property and the trigger have to fit each other.
    /// </summary>
    /// <param name="property">The variation of the property.</param>
    /// <param name="trigger">The variation of the trigger.</param>
    /// <param name="expected">The name of the problem.</param>
    [TestCase(ContentVariation.Culture, ContentVariation.Nothing, "None")]
    [TestCase(ContentVariation.Culture, ContentVariation.Culture, "None")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Culture, "TriggerVariesByCulture")]
    [TestCase(ContentVariation.Segment, ContentVariation.Nothing, "PropertyVariesBySegment")]
    [TestCase(ContentVariation.Segment, ContentVariation.Segment, "PropertyVariesBySegment")]
    [TestCase(ContentVariation.Nothing, ContentVariation.Segment, "TriggerVariesBySegment")]
    [TestCase(ContentVariation.Nothing, ContentVariation.CultureAndSegment, "TriggerVariesBySegment")]
    public void The_variations_have_to_fit(ContentVariation property, ContentVariation trigger, string expected)
    {
        ContentType type = Type("page", ContentVariation.CultureAndSegment);
        PropertyType a = Add(type, "a", variations: trigger);
        PropertyType b = Add(type, "b", variations: property);

        ConditionProblem problem = ConditionCheck.Check(type, b, Condition(a.Key));

        Assert.That(problem.ToString(), Is.EqualTo(expected));
    }

    /// <summary>
    /// A property only varies on a type that varies, so on an invariant type a composition property counts as invariant.
    /// </summary>
    [Test]
    public void A_property_that_varies_on_an_invariant_type_counts_as_invariant()
    {
        ContentType composition = Type("seo", ContentVariation.Culture);
        PropertyType trigger = Add(composition, "a", variations: ContentVariation.Culture);
        ContentType type = Type("page");
        PropertyType property = Add(type, "b");
        Assert.That(type.AddContentType(composition), Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(ConditionCheck.VariesByCulture(type, trigger), Is.False);
            Assert.That(ConditionCheck.VariesByCulture(composition, trigger), Is.True);
            Assert.That(ConditionCheck.Check(type, property, Condition(trigger.Key)), Is.EqualTo(ConditionProblem.None));
        });
    }

    /// <summary>
    /// Every problem has its own message.
    /// </summary>
    /// <param name="problem">The name of the problem.</param>
    /// <param name="expected">The message.</param>
    [TestCase("TriggerMissing", "Show only when on 'b': the property it depends on does not exist on this document type or its compositions.")]
    [TestCase("TriggerIsProperty", "Show only when on 'b': a property cannot depend on itself.")]
    [TestCase("PropertyVariesBySegment", "Show only when on 'b': a property that varies by segment cannot have this rule.")]
    [TestCase("TriggerVariesBySegment", "Show only when on 'b': 'a' varies by segment and cannot be used.")]
    [TestCase("TriggerVariesByCulture", "Show only when on 'b': 'a' varies by language and 'b' does not, so there is no single value to look at.")]
    [TestCase("ComparisonNotAllowed", "Show only when on 'b': 'contains' cannot be used with 'a'.")]
    [TestCase("ValueMissing", "Show only when on 'b': the comparison needs a value.")]
    [TestCase("ValueNotExpected", "Show only when on 'b': the comparison takes no value.")]
    [TestCase("ValueNotANumber", "Show only when on 'b': 'x' is not a number.")]
    [TestCase("ValueNotABoolean", "Show only when on 'b': the value must be true or false.")]
    public void Each_problem_has_its_message(string problem, string expected)
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a");
        PropertyType property = Add(type, "b");
        var condition = new RuleCondition { Trigger = trigger.Key, Comparison = ConditionComparison.Contains, Value = "x" };

        string message = ConditionCheck.Message(Enum.Parse<ConditionProblem>(problem), Rule, property, trigger, condition);

        Assert.That(message, Is.EqualTo(expected));
    }

    private static void AssertProblem(ConditionProblem expected, string editor, ConditionComparison comparison, string? value)
    {
        ContentType type = Type("page");
        PropertyType trigger = Add(type, "a", editor);
        PropertyType property = Add(type, "b");
        var condition = new RuleCondition { Trigger = trigger.Key, Comparison = comparison, Value = value };

        Assert.That(ConditionCheck.Check(type, property, condition), Is.EqualTo(expected));
    }

    private static RuleCondition Condition(Guid trigger) =>
        new() { Trigger = trigger, Comparison = ConditionComparison.IsEmpty };

    private static ContentType Type(string alias, ContentVariation variations = ContentVariation.Nothing) =>
        new(ShortStringHelper, -1) { Alias = alias, Name = alias, Key = Guid.NewGuid(), Variations = variations };

    private static PropertyType Add(
        ContentType type,
        string alias,
        string editor = "Umbraco.TextBox",
        ContentVariation variations = ContentVariation.Nothing)
    {
        var property = new PropertyType(ShortStringHelper, editor, ValueStorageType.Nvarchar)
        {
            Alias = alias,
            Name = alias,
            Key = Guid.NewGuid(),
            Variations = variations,
        };
        Assert.That(type.AddPropertyType(property, "content", "Content"), Is.True);
        return property;
    }
}
