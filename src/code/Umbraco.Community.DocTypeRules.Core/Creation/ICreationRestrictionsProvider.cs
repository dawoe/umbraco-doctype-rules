// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Core.Creation;

/// <summary>
/// Answers which document types have a creation restriction. The answer is cached until the rules change.
/// </summary>
internal interface ICreationRestrictionsProvider
{
    /// <summary>
    /// Gets the restrictions. Rules that cannot be read restrict nothing: the failure is logged and not thrown, and the
    /// next call reads again. Only a cancelled call throws.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The restriction per document type key, without the types that have none.</returns>
    Task<IReadOnlyDictionary<Guid, CreationRestriction>> GetAsync(CancellationToken ct);
}
