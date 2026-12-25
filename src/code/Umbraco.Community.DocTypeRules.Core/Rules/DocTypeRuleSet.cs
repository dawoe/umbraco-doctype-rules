// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// All rules of one document type, as stored in its JSON document. Members this version does not know are kept in
/// <see cref="Extra"/> and written back unchanged.
/// </summary>
internal sealed class DocTypeRuleSet
{
    /// <summary>
    /// The schema version this version of the package writes.
    /// </summary>
    public const int CurrentSchemaVersion = 1;

    private DocumentRules document = new();
    private Dictionary<Guid, PropertyRules> properties = [];
    private Dictionary<Guid, ContainerRules> containers = [];

    /// <summary>
    /// Gets or sets the version of the schema of the document.
    /// </summary>
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>
    /// Gets or sets the rules of the document type itself.
    /// </summary>
    public DocumentRules Document
    {
        get => this.document;
        set => this.document = value ?? new();
    }

    /// <summary>
    /// Gets or sets the rules per property, by property type key.
    /// </summary>
    public Dictionary<Guid, PropertyRules> Properties
    {
        get => this.properties;
        set => this.properties = value ?? [];
    }

    /// <summary>
    /// Gets or sets the rules per container (tab or group), by container key.
    /// </summary>
    public Dictionary<Guid, ContainerRules> Containers
    {
        get => this.containers;
        set => this.containers = value ?? [];
    }

    /// <summary>
    /// Gets or sets the members this version does not know.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    /// <summary>
    /// Gets a value indicating whether no section holds any data, known or unknown.
    /// </summary>
    [JsonIgnore]
    public bool IsEmpty =>
        (this.Extra is null || this.Extra.Count == 0)
        && this.Document.IsEmpty
        && this.Properties.Values.All(section => section is null || section.IsEmpty)
        && this.Containers.Values.All(section => section is null || section.IsEmpty);
}
