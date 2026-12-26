// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;

namespace Umbraco.Community.DocTypeRules.Core.Protection;

/// <summary>
/// The keys of the document types that have a protection rule.
/// </summary>
/// <param name="PreventUnpublish">The document types whose content cannot be unpublished.</param>
/// <param name="PreventDelete">The document types whose content cannot be deleted.</param>
internal sealed record ProtectedTypes(IReadOnlySet<Guid> PreventUnpublish, IReadOnlySet<Guid> PreventDelete)
{
    /// <summary>
    /// Gets the value for when no document type has a protection rule.
    /// </summary>
    public static ProtectedTypes None { get; } = new(FrozenSet<Guid>.Empty, FrozenSet<Guid>.Empty);

    /// <summary>
    /// Gets a value indicating whether no document type has a protection rule.
    /// </summary>
    public bool IsEmpty => this.PreventUnpublish.Count == 0 && this.PreventDelete.Count == 0;
}
