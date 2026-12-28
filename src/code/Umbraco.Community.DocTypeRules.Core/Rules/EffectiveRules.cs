// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The rules that apply to content of a document type.
/// </summary>
/// <param name="DocumentTypeKey">The key of the document type.</param>
/// <param name="Document">
/// The stored rules of the document type itself; those of its compositions do not apply. The document types of one
/// request share the stored sections, so they must not be changed.
/// </param>
/// <param name="Properties">
/// The property rules of the document type and of all its compositions, by property type key. A property that cannot be
/// hidden has an entry too.
/// </param>
/// <param name="Containers">The container rules of the document type and of all its compositions, by container key.</param>
internal sealed record EffectiveRules(
    Guid DocumentTypeKey,
    DocumentRules Document,
    Dictionary<Guid, EffectivePropertyRules> Properties,
    Dictionary<Guid, EffectiveContainerRules> Containers);
