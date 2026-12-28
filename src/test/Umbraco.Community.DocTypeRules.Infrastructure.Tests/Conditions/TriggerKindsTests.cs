// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="TriggerKinds"/>.
/// </summary>
[TestFixture]
internal sealed class TriggerKindsTests
{
    /// <summary>
    /// The kind follows from the schema alias of the property editor.
    /// </summary>
    /// <param name="alias">The schema alias.</param>
    /// <param name="expected">The name of the kind.</param>
    [TestCase("Umbraco.TrueFalse", "boolean")]
    [TestCase("Umbraco.TextBox", "text")]
    [TestCase("Umbraco.TextArea", "text")]
    [TestCase("Umbraco.RadioButtonList", "text")]
    [TestCase("Umbraco.EmailAddress", "text")]
    [TestCase("Umbraco.Integer", "number")]
    [TestCase("Umbraco.Decimal", "number")]
    [TestCase("Umbraco.DropDown.Flexible", "list")]
    [TestCase("Umbraco.CheckBoxList", "list")]
    [TestCase("Umbraco.Tags", "list")]
    [TestCase("Umbraco.ContentPicker", "other")]
    [TestCase("umbraco.textbox", "other")]
    [TestCase(null, "other")]
    public void The_kind_follows_from_the_property_editor(string? alias, string expected) =>
        Assert.That(Name(TriggerKinds.Of(alias), new TriggerKindConverter()), Is.EqualTo(expected));

    /// <summary>
    /// Every kind has its own comparisons, stored by name.
    /// </summary>
    /// <param name="kind">The name of the kind.</param>
    /// <param name="expected">The names of the comparisons.</param>
    [TestCase("boolean", "equals")]
    [TestCase("text", "equals,notEquals,isEmpty,isNotEmpty")]
    [TestCase("number", "equals,notEquals,isEmpty,isNotEmpty")]
    [TestCase("list", "contains,notContains,isEmpty,isNotEmpty")]
    [TestCase("other", "isEmpty,isNotEmpty")]
    public void A_kind_has_its_comparisons(string kind, string expected)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new TriggerKindConverter());
        TriggerKind parsed = JsonSerializer.Deserialize<TriggerKind>($"\"{kind}\"", options);

        IEnumerable<string> names = TriggerKinds.Comparisons(parsed)
            .Select(comparison => Name(comparison, new ConditionComparisonConverter()));

        Assert.That(string.Join(',', names), Is.EqualTo(expected));
    }

    /// <summary>
    /// Only the two comparisons about emptiness have no value.
    /// </summary>
    /// <param name="comparison">The name of the comparison.</param>
    /// <param name="expected">Whether it needs a value.</param>
    [TestCase("equals", true)]
    [TestCase("notEquals", true)]
    [TestCase("contains", true)]
    [TestCase("notContains", true)]
    [TestCase("isEmpty", false)]
    [TestCase("isNotEmpty", false)]
    public void A_comparison_needs_a_value_unless_it_is_about_emptiness(string comparison, bool expected)
    {
        RuleCondition condition = JsonSerializer.Deserialize<RuleCondition>(
            $$"""{"Trigger":"{{Guid.NewGuid()}}","Comparison":"{{comparison}}"}""")!;

        Assert.That(TriggerKinds.NeedsValue(condition.Comparison), Is.EqualTo(expected));
    }

    /// <summary>
    /// A comparison is a name, never a number.
    /// </summary>
    [Test]
    public void A_number_is_not_a_comparison() =>
        Assert.That(
            () => JsonSerializer.Deserialize<RuleCondition>($$"""{"Trigger":"{{Guid.NewGuid()}}","Comparison":1}"""),
            Throws.TypeOf<JsonException>());

    private static string Name<T>(T value, System.Text.Json.Serialization.JsonConverter converter)
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(converter);
        return JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(value, options))!;
    }
}
