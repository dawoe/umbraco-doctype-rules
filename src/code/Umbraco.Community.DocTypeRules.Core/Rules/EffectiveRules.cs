// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The rules that apply to content of a document type.
/// </summary>
/// <param name="DocumentTypeKey">The key of the document type.</param>
/// <param name="Document">The rules of the document type itself; those of its compositions do not apply.</param>
/// <param name="Properties">The property rules of the document type and of all its compositions, by property type key.</param>
/// <param name="Containers">The container rules of the document type itself, by container key.</param>
internal sealed record EffectiveRules(
    Guid DocumentTypeKey,
    DocumentRules Document,
    IReadOnlyDictionary<Guid, PropertyRules> Properties,
    IReadOnlyDictionary<Guid, ContainerRules> Containers);
