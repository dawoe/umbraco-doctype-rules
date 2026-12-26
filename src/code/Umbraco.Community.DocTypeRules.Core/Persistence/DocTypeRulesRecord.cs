// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Persistence;

/// <summary>
/// The stored rules of one document type.
/// </summary>
public sealed class DocTypeRulesRecord
{
    /// <summary>
    /// Gets or sets the key of the document type. It is the primary key: there is at most one record per document type,
    /// and a record has the same identity in every environment.
    /// </summary>
    public Guid DocumentTypeKey { get; set; }

    /// <summary>
    /// Gets or sets the version of the schema of <see cref="Rules"/>.
    /// </summary>
    public int SchemaVersion { get; set; }

    /// <summary>
    /// Gets or sets the serialized rules.
    /// </summary>
    public string Rules { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the moment of the last change, in UTC.
    /// </summary>
    public DateTime Updated { get; set; }
}
