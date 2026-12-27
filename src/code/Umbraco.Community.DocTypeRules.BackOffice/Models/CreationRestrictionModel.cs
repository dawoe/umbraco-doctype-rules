// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// How often a page of a document type may exist.
/// </summary>
internal sealed class CreationRestrictionModel
{
    /// <summary>
    /// Gets or sets the mode.
    /// </summary>
    [JsonRequired]
    [JsonConverter(typeof(CreationModeConverter))]
    public CreationMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the keys of the boundary document types, only with once under an ancestor.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Guid>? BoundaryTypes { get; set; }
}
