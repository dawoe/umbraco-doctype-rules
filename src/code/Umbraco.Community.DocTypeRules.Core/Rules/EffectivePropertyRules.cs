// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Umbraco.Community.DocTypeRules.Core.Conditions;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The rules of one property as they apply to content.
/// </summary>
internal sealed class EffectivePropertyRules
{
    /// <summary>
    /// Gets or sets a value indicating whether a rule can hide the property: false when it cannot, otherwise null.
    /// </summary>
    public bool? CanHide { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the property is hidden from the current user. It tidies the screen; it is not access control.
    /// </summary>
    public bool Hidden { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current user cannot edit the property. It tidies the screen; it is not access control.
    /// </summary>
    public bool ReadOnly { get; set; }

    /// <summary>
    /// Gets or sets the conditions that must hold for the property to show; null when it always shows.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EffectiveCondition>? ShowWhen { get; set; }

    /// <summary>
    /// Gets or sets the conditions that make the property mandatory while they hold; null when no rule does.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<EffectiveCondition>? MandatoryWhen { get; set; }

    /// <summary>
    /// Gets or sets the stored members this version does not know.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
