// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections;
using System.Globalization;
using System.Text.Json;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Answers whether a condition holds for the value of its trigger. The client has the same evaluator; both run the
/// cases of <c>condition-cases.json</c>, so a change starts with a case there.
/// </summary>
internal static class ConditionEvaluator
{
    /// <summary>
    /// Evaluates a condition.
    /// </summary>
    /// <param name="kind">The kind of the trigger.</param>
    /// <param name="raw">
    /// The value of the trigger: null, a string, a boolean, a number, a <see cref="JsonElement"/> or a list of options.
    /// </param>
    /// <param name="comparison">The comparison.</param>
    /// <param name="value">The value compared with, or null for a comparison without one.</param>
    /// <returns>Whether the condition holds; false for a comparison the kind does not allow.</returns>
    public static bool Evaluate(TriggerKind kind, object? raw, ConditionComparison comparison, string? value)
    {
        if (!TriggerKinds.Comparisons(kind).Contains(comparison))
        {
            return false;
        }

        object? actual = raw is JsonElement element ? Unwrap(element) : raw;
        string expected = value ?? string.Empty;

        return comparison switch
        {
            ConditionComparison.Equals => IsEqual(kind, actual, expected),
            ConditionComparison.NotEquals => !IsEqual(kind, actual, expected),
            ConditionComparison.Contains => HasOption(actual, expected),
            ConditionComparison.NotContains => !HasOption(actual, expected),
            ConditionComparison.IsEmpty => IsEmpty(kind, actual),
            ConditionComparison.IsNotEmpty => !IsEmpty(kind, actual),
            _ => false,
        };
    }

    private static bool IsEqual(TriggerKind kind, object? actual, string expected)
    {
        if (kind == TriggerKind.Boolean)
        {
            // An empty toggle is off, so "is off" holds for no value at all.
            return expected switch
            {
                "true" => IsOn(actual),
                "false" => !IsOn(actual),
                _ => false,
            };
        }

        if (IsEmpty(kind, actual))
        {
            return false;
        }

        string? text = ScalarText(actual);

        if (kind == TriggerKind.Number)
        {
            return TryParseNumber(text, out decimal left) && TryParseNumber(expected, out decimal right) && left == right;
        }

        return text is not null && string.Equals(text.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOn(object? actual) => actual is true || ScalarText(actual) is "1" or "true";

    private static bool HasOption(object? actual, string expected) =>
        Options(actual).Contains(expected.Trim(), StringComparer.Ordinal);

    private static bool IsEmpty(TriggerKind kind, object? actual) => kind switch
    {
        TriggerKind.List => Options(actual).Count == 0,
        TriggerKind.Other => IsEmptyOther(actual),
        _ => actual is null || (actual is string text && string.IsNullOrWhiteSpace(text)),
    };

    /// <summary>
    /// Reads a number the way a condition on a number does.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="number">The number.</param>
    /// <returns>Whether the text is a number.</returns>
    internal static bool TryParseNumber(string? text, out decimal number) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);

    // Null for what is not a single value. A number gets its shortest form: the client cannot tell 1.0 from 1.
    private static string? ScalarText(object? actual) => actual switch
    {
        string text => text,
        bool flag => flag ? "true" : "false",
        decimal number => number.ToString("0.############################", CultureInfo.InvariantCulture),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => null,
    };

    private static List<string> Options(object? actual)
    {
        IEnumerable<string?> entries = actual switch
        {
            string text => SplitOptions(text),
            JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Select(EntryText),
            IEnumerable list => list.Cast<object?>()
                .Select(entry => entry is JsonElement element ? EntryText(element) : ScalarText(entry)),
            _ => [ScalarText(actual)],
        };

        return entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry))
            .Select(entry => entry!.Trim())
            .ToList();
    }

    private static IEnumerable<string?> SplitOptions(string text) =>
        text.TrimStart().StartsWith('[') && TryParseJson(text, out JsonElement json) && json.ValueKind == JsonValueKind.Array
            ? json.EnumerateArray().Select(EntryText)
            : text.Split(',');

    private static string? EntryText(JsonElement entry) => entry.ValueKind switch
    {
        JsonValueKind.String => entry.GetString(),
        JsonValueKind.Null => null,
        JsonValueKind.Number => ScalarText(Unwrap(entry)),
        _ => entry.GetRawText(),
    };

    private static bool IsEmptyOther(object? actual)
    {
        switch (actual)
        {
            case null:
                return true;
            case string text:
                if (string.IsNullOrWhiteSpace(text))
                {
                    return true;
                }

                return text.TrimStart() is ['{' or '[', ..] && TryParseJson(text, out JsonElement json) && IsEmptyJson(json);
            case JsonElement element:
                return IsEmptyJson(element);
            case IEnumerable list:
                return !list.Cast<object?>().Any();
            default:
                return false;
        }
    }

    // An array without items, an object without members, a block value without blocks or a date value without a date.
    private static bool IsEmptyJson(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.Array => json.GetArrayLength() == 0,
        JsonValueKind.Object =>
            !json.EnumerateObject().Any()
            || (json.TryGetProperty("contentData", out JsonElement blocks)
                && blocks.ValueKind == JsonValueKind.Array
                && blocks.GetArrayLength() == 0)
            || (json.TryGetProperty("date", out JsonElement date) && IsBlank(date)),
        _ => false,
    };

    private static bool IsBlank(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null
        || (element.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(element.GetString()));

    // Arrays and objects stay as they are.
    private static object? Unwrap(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => null,
        JsonValueKind.String => element.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => element.TryGetDecimal(out decimal number) ? number : element.GetDouble(),
        _ => element,
    };

    private static bool TryParseJson(string text, out JsonElement json)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            json = document.RootElement.Clone();
            return true;
        }
        catch (JsonException)
        {
            json = default;
            return false;
        }
    }
}
