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
    /// Gets or sets the members this version does not know; they are stored and returned unchanged.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
