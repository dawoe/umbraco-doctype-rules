// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Rules;
using Aliases = Umbraco.Cms.Core.Constants.PropertyEditors.Aliases;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Which kind a property editor is, and what each kind can be compared on.
/// </summary>
internal static class TriggerKinds
{
    private static readonly IReadOnlyList<ConditionComparison> BooleanComparisons = [ConditionComparison.Equals];

    private static readonly IReadOnlyList<ConditionComparison> SingleValueComparisons =
    [
        ConditionComparison.Equals,
        ConditionComparison.NotEquals,
        ConditionComparison.IsEmpty,
        ConditionComparison.IsNotEmpty,
    ];

    private static readonly IReadOnlyList<ConditionComparison> ListComparisons =
    [
        ConditionComparison.Contains,
        ConditionComparison.NotContains,
        ConditionComparison.IsEmpty,
        ConditionComparison.IsNotEmpty,
    ];

    private static readonly IReadOnlyList<ConditionComparison> OtherComparisons =
    [
        ConditionComparison.IsEmpty,
        ConditionComparison.IsNotEmpty,
    ];

    /// <summary>
    /// Gets the kind of a trigger with this property editor.
    /// </summary>
    /// <param name="propertyEditorAlias">The schema alias of the property editor.</param>
    /// <returns>The kind; <see cref="TriggerKind.Other"/> for an editor that is not known.</returns>
    public static TriggerKind Of(string? propertyEditorAlias) => propertyEditorAlias switch
    {
        Aliases.Boolean => TriggerKind.Boolean,
        Aliases.TextBox or Aliases.TextArea or Aliases.RadioButtonList or Aliases.EmailAddress => TriggerKind.Text,
        Aliases.Integer or Aliases.Decimal => TriggerKind.Number,
        Aliases.DropDownListFlexible or Aliases.CheckBoxList or Aliases.Tags => TriggerKind.List,
        _ => TriggerKind.Other,
    };

    /// <summary>
    /// Gets the comparisons a trigger of this kind allows.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The comparisons.</returns>
    public static IReadOnlyList<ConditionComparison> Comparisons(TriggerKind kind) => kind switch
    {
        TriggerKind.Boolean => BooleanComparisons,
        TriggerKind.Text or TriggerKind.Number => SingleValueComparisons,
        TriggerKind.List => ListComparisons,
        _ => OtherComparisons,
    };

    /// <summary>
    /// Gets a value indicating whether a comparison compares with a value.
    /// </summary>
    /// <param name="comparison">The comparison.</param>
    /// <returns>False for the comparisons about emptiness.</returns>
    public static bool NeedsValue(ConditionComparison comparison) =>
        comparison is not (ConditionComparison.IsEmpty or ConditionComparison.IsNotEmpty);
}
