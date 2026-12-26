// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The rules of a document type itself.
/// </summary>
internal sealed class DocumentRules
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
    /// Gets or sets the members this version does not know.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>
    /// Gets a value indicating whether the section holds no data. A typed member added to this section must be taken
    /// into account here, or a set holding only that member is deleted instead of saved.
    /// </summary>
    [JsonIgnore]
    public bool IsEmpty => !this.PreventUnpublish && !this.PreventDelete && (this.Extra is null || this.Extra.Count == 0);
}
