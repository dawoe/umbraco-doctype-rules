// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// A condition with everything the content editor needs to evaluate it.
/// </summary>
internal sealed class EffectiveConditionModel
{
    /// <summary>
    /// Gets or sets the alias of the property whose value is compared.
    /// </summary>
    public string TriggerAlias { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the kind of value the trigger holds.
    /// </summary>
    [JsonConverter(typeof(TriggerKindConverter))]
    public TriggerKind Kind { get; set; }

    /// <summary>
    /// Gets or sets how the value is compared.
    /// </summary>
    [JsonConverter(typeof(ConditionComparisonConverter))]
    public ConditionComparison Comparison { get; set; }

    /// <summary>
    /// Gets or sets the value compared with. A comparison about emptiness has none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the property the condition is on has a value per language.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool VariesByCulture { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the trigger has a value per language.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TriggerVariesByCulture { get; set; }
}
