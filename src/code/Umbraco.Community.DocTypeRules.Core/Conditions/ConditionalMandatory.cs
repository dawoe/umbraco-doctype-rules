// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Answers whether a property is mandatory now. The client has the same decision; both run the cases of
/// <c>mandatory-cases.json</c>, so a change starts with a case there.
/// </summary>
internal static class ConditionalMandatory
{
    /// <summary>
    /// Decides whether the rules make a property mandatory: its mandatory conditions hold, and so do the conditions
    /// that show it, because a hidden property is never mandatory.
    /// </summary>
    /// <param name="rules">The effective rules of the property.</param>
    /// <param name="culture">The language the property is judged in, or null for an invariant property.</param>
    /// <param name="read">The raw value of a sibling by alias and language; a null language is the invariant value.</param>
    /// <returns>Whether the property is mandatory; false when no rule says so.</returns>
    public static bool IsMandatory(EffectivePropertyRules rules, string? culture, Func<string, string?, object?> read)
    {
        return rules.MandatoryWhen is { Count: > 0 } mandatoryWhen
            && mandatoryWhen.TrueForAll(Holds)
            && (rules.ShowWhen is null || rules.ShowWhen.TrueForAll(Holds));

        bool Holds(EffectiveCondition condition) => ConditionEvaluator.Evaluate(
            condition.Kind,
            read(condition.TriggerAlias, condition.TriggerVariesByCulture ? culture : null),
            condition.Comparison,
            condition.Value);
    }
}
