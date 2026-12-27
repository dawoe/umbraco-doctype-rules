// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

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
    /// Gets or sets the stored members this version does not know.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
