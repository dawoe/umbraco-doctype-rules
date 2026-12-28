// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The rules of one property.
/// </summary>
internal sealed class PropertyRules
{
    /// <summary>
    /// Gets or sets the conditions that must hold for the property to show.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RuleCondition>? ShowWhen { get; set; }

    /// <summary>
    /// Gets or sets the members this version does not know.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>
    /// Gets a value indicating whether the section holds no data. A typed member added to this section must be taken
    /// into account here, or a set holding only that member is deleted instead of saved.
    /// </summary>
    [JsonIgnore]
    public bool IsEmpty => this.ShowWhen is null && (this.Extra is null || this.Extra.Count == 0);
}
