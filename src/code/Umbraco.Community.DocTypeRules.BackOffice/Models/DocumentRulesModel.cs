// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The rules of a document type itself.
/// </summary>
internal sealed class DocumentRulesModel
{
    /// <summary>
    /// Gets or sets a value indicating whether content of this document type cannot be unpublished.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PreventUnpublish { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether content of this document type cannot be deleted.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PreventDelete { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the preview button is not shown in the content editor of this document
    /// type. It tidies the screen; it is not access control.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HidePreview { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the links box is not shown in the content editor of this document type.
    /// It tidies the screen; it is not access control.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HideLinks { get; set; }

    /// <summary>
    /// Gets or sets how often a page of this document type may exist; null for no restriction.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CreationRestrictionModel? Creation { get; set; }

    /// <summary>
    /// Gets or sets the members this version does not know; they are stored and returned unchanged.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
