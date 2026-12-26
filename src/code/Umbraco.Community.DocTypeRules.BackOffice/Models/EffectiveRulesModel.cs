// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The rules that apply to content of a document type.
/// </summary>
internal sealed class EffectiveRulesModel
{
    /// <summary>
    /// Gets or sets the key of the document type.
    /// </summary>
    public required Guid DocumentTypeKey { get; set; }

    /// <summary>
    /// Gets or sets the rules of the document type itself.
    /// </summary>
    public required DocumentRulesModel Document { get; set; }

    /// <summary>
    /// Gets or sets the property rules of the document type and its compositions, by property type key.
    /// </summary>
    public required Dictionary<Guid, PropertyRulesModel> Properties { get; set; }

    /// <summary>
    /// Gets or sets the container rules of the document type itself, by container key.
    /// </summary>
    public required Dictionary<Guid, ContainerRulesModel> Containers { get; set; }
}
