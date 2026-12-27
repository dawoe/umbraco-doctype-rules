// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// How often a page of a document type may exist. No restriction is the absence of this object.
/// </summary>
internal sealed class CreationRestriction
{
    /// <summary>
    /// Gets or sets the mode. It is required: a value without a mode is not read as the first one.
    /// </summary>
    [JsonRequired]
    [JsonConverter(typeof(CreationModeConverter))]
    public CreationMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the keys of the boundary document types, only with <see cref="CreationMode.OnceUnderAncestor"/>.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Guid>? BoundaryTypes { get; set; }
}
