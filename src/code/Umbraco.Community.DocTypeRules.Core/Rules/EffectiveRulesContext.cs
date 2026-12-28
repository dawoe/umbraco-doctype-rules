// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// What an <see cref="IEffectiveRulesContributor"/> can base its rules on. The document types of one request
/// share the stored sections: a contributor only reads them.
/// </summary>
/// <param name="ContentType">The document type, with its compositions.</param>
/// <param name="UserGroupAliases">The aliases of the user groups of the user.</param>
/// <param name="Properties">The stored property rules of the document type and its compositions, by property type key.</param>
/// <param name="Containers">The stored container rules of the document type and its compositions, by container key.</param>
internal sealed record EffectiveRulesContext(
    IContentType ContentType,
    IReadOnlyCollection<string> UserGroupAliases,
    IReadOnlyDictionary<Guid, PropertyRules> Properties,
    IReadOnlyDictionary<Guid, ContainerRules> Containers);
