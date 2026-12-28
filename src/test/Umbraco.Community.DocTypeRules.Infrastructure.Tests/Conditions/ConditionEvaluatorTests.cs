// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="ConditionEvaluator"/>.
/// </summary>
[TestFixture]
internal sealed class ConditionEvaluatorTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Gets every shared case, once with the value as the backoffice holds it and once as it is stored.
    /// </summary>
    private static IEnumerable<TestCaseData> Cases
    {
        get
        {
            string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "condition-cases.json");
            using var document = JsonDocument.Parse(File.ReadAllText(path));

            foreach (JsonElement item in document.RootElement.EnumerateArray())
            {
                string name = item.GetProperty("name").GetString()!;
                TriggerKind kind = Read<TriggerKind>(item.GetProperty("kind"), new TriggerKindConverter());
                ConditionComparison comparison = Read<ConditionComparison>(item.GetProperty("comparison"), new ConditionComparisonConverter());
                string? value = item.TryGetProperty("value", out JsonElement stored) ? stored.GetString() : null;
                bool expected = item.GetProperty("expected").GetBoolean();

                foreach (string shape in new[] { "browser", "stored" })
                {
                    yield return new TestCaseData(kind, item.GetProperty(shape).Clone(), comparison, value, expected)
                        .SetName($"{name} ({shape})");
                }
            }
        }
    }

    /// <summary>
    /// The shared cases hold for both shapes of a value.
    /// </summary>
    /// <param name="kind">The kind of the trigger.</param>
    /// <param name="raw">The value of the trigger.</param>
    /// <param name="comparison">The comparison.</param>
    /// <param name="value">The value compared with.</param>
    /// <param name="expected">Whether the condition holds.</param>
    [TestCaseSource(nameof(Cases))]
    public void A_shared_case_is_answered(TriggerKind kind, object raw, ConditionComparison comparison, string? value, bool expected) =>
        Assert.That(ConditionEvaluator.Evaluate(kind, raw, comparison, value), Is.EqualTo(expected));

    /// <summary>
    /// A number that is not wrapped in JSON turns a toggle on.
    /// </summary>
    [Test]
    public void A_stored_number_is_read_as_it_is() =>
        Assert.That(ConditionEvaluator.Evaluate(TriggerKind.Boolean, 1, ConditionComparison.Equals, "true"), Is.True);

    /// <summary>
    /// A decimal is rendered in its shortest form, because the backoffice cannot tell 1.0 from 1.
    /// </summary>
    [Test]
    public void A_decimal_is_read_in_its_shortest_form() =>
        Assert.Multiple(() =>
        {
            Assert.That(ConditionEvaluator.Evaluate(TriggerKind.Boolean, 1.0m, ConditionComparison.Equals, "true"), Is.True);
            Assert.That(ConditionEvaluator.Evaluate(TriggerKind.Text, 1.50m, ConditionComparison.Equals, "1.5"), Is.True);
            Assert.That(
                ConditionEvaluator.Evaluate(TriggerKind.List, new[] { 1.0m }, ConditionComparison.Contains, "1"),
                Is.True);
        });

    /// <summary>
    /// A list of options can be passed as it is.
    /// </summary>
    [Test]
    public void A_list_of_options_is_read_as_it_is() =>
        Assert.That(
            ConditionEvaluator.Evaluate(TriggerKind.List, new[] { "a", "b" }, ConditionComparison.Contains, "b"),
            Is.True);

    private static T Read<T>(JsonElement element, System.Text.Json.Serialization.JsonConverter converter)
    {
        var options = new JsonSerializerOptions(Options);
        options.Converters.Add(converter);
        return element.Deserialize<T>(options)!;
    }
}
