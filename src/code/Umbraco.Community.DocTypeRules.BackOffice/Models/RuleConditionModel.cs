// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// A condition on the value of another property, the trigger.
/// </summary>
internal sealed class RuleConditionModel
{
    /// <summary>
    /// Gets or sets the key of the property type whose value is compared.
    /// </summary>
    [JsonRequired]
    public Guid Trigger { get; set; }

    /// <summary>
    /// Gets or sets how the value is compared.
    /// </summary>
    [JsonRequired]
    [JsonConverter(typeof(ConditionComparisonConverter))]
    public ConditionComparison Comparison { get; set; }

    /// <summary>
    /// Gets or sets the value compared with. A comparison about emptiness has none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; set; }
}
