// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// All rules of one document type. A section that is null or left out is empty.
/// </summary>
internal sealed class RuleSetModel
{
    private DocumentRulesModel document = new();
    private Dictionary<Guid, PropertyRulesModel> properties = [];
    private Dictionary<Guid, ContainerRulesModel> containers = [];

    /// <summary>
    /// Gets or sets the version of the schema of the rules. Saved rules get the current version.
    /// </summary>
    public int SchemaVersion { get; set; } = DocTypeRuleSet.CurrentSchemaVersion;

    /// <summary>
    /// Gets or sets the rules of the document type itself.
    /// </summary>
    public DocumentRulesModel Document
    {
        get => this.document;
        set => this.document = value ?? new();
    }

    /// <summary>
    /// Gets or sets the rules per property, by property type key.
    /// </summary>
    public Dictionary<Guid, PropertyRulesModel> Properties
    {
        get => this.properties;
        set => this.properties = value ?? [];
    }

    /// <summary>
    /// Gets or sets the rules per container (tab or group), by container key.
    /// </summary>
    public Dictionary<Guid, ContainerRulesModel> Containers
    {
        get => this.containers;
        set => this.containers = value ?? [];
    }

    /// <summary>
    /// Gets or sets the members this version does not know; they are stored and returned unchanged.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}
