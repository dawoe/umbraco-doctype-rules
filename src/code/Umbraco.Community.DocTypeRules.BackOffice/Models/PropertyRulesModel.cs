// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The rules of one property.
/// </summary>
internal sealed class PropertyRulesModel
{
    /// <summary>
    /// Gets or sets the aliases of the user groups that do not see the property. It tidies the screen; it is not access control.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? HideForGroups { get; set; }

    /// <summary>
    /// Gets or sets the aliases of the user groups that cannot edit the property. It tidies the screen; it is not access control.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? ReadOnlyForGroups { get; set; }

    /// <summary>
    /// Gets or sets the conditions that must hold for the property to show.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RuleConditionModel>? ShowWhen { get; set; }

    /// <summary>
    /// Gets or sets the conditions that make the property mandatory while they hold.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<RuleConditionModel>? MandatoryWhen { get; set; }

    /// <summary>
    /// Gets or sets the members this version does not know; they are stored and returned unchanged.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
