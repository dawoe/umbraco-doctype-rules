// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The document types that have a protection rule.
/// </summary>
internal sealed class ProtectedTypesResponseModel
{
    /// <summary>
    /// Gets or sets the keys of the document types whose pages cannot be unpublished.
    /// </summary>
    public required IReadOnlyList<Guid> PreventUnpublish { get; set; }

    /// <summary>
    /// Gets or sets the keys of the document types whose pages cannot be deleted.
    /// </summary>
    public required IReadOnlyList<Guid> PreventDelete { get; set; }
}
