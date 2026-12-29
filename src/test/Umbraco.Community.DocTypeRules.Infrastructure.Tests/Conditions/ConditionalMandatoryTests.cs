// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Tests for <see cref="ConditionalMandatory"/>.
/// </summary>
[TestFixture]
internal sealed class ConditionalMandatoryTests
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Gets every shared case, once with the values as the backoffice holds them and once as they are stored.
    /// </summary>
    private static IEnumerable<TestCaseData> Cases
    {
        get
        {
            string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "mandatory-cases.json");
            using var document = JsonDocument.Parse(File.ReadAllText(path));

            foreach (JsonElement item in document.RootElement.EnumerateArray())
            {
                string name = item.GetProperty("name").GetString()!;
                EffectivePropertyRules rules = item.Deserialize<EffectivePropertyRules>(Options)!;
                string? culture = item.GetProperty("culture").GetString();
                bool expected = item.GetProperty("expected").GetBoolean();

                foreach (string shape in new[] { "browser", "stored" })
                {
                    Dictionary<(string Alias, string? Culture), object> values = item.GetProperty("values")
                        .EnumerateArray()
                        .ToDictionary(
                            entry => (
                                entry.GetProperty("alias").GetString()!,
                                entry.TryGetProperty("culture", out JsonElement language) ? language.GetString() : null),
                            entry => (object)entry.GetProperty(shape).Clone());

                    yield return new TestCaseData(rules, culture, values, expected).SetName($"{name} ({shape})");
                }
            }
        }
    }

    /// <summary>
    /// The shared cases hold for both shapes of the values.
    /// </summary>
    /// <param name="rules">The rules of the property.</param>
    /// <param name="culture">The language the property is judged in.</param>
    /// <param name="values">The values of the siblings.</param>
    /// <param name="expected">Whether the property is mandatory.</param>
    [TestCaseSource(nameof(Cases))]
    public void A_shared_case_is_answered(
        EffectivePropertyRules rules,
        string? culture,
        Dictionary<(string Alias, string? Culture), object> values,
        bool expected) =>
        Assert.That(
            ConditionalMandatory.IsMandatory(rules, culture, (alias, language) => values.GetValueOrDefault((alias, language))),
            Is.EqualTo(expected));
}
