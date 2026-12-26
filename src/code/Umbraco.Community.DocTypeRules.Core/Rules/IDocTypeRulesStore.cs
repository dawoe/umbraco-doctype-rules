// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Reads and writes the rules per document type. Reads are cached; a write clears the cache on every server.
/// </summary>
internal interface IDocTypeRulesStore
{
    /// <summary>
    /// Gets the rules of a document type.
    /// </summary>
    /// <remarks>
    /// A stored row that cannot be read is logged and reads as an empty set, so a caller must not write an empty set
    /// back only because it read one.
    /// </remarks>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The rules, or null when none are stored. The caller owns the instance.</returns>
    Task<DocTypeRuleSet?> GetAsync(Guid documentTypeKey, CancellationToken ct);

    /// <summary>
    /// Gets the rules of several document types.
    /// </summary>
    /// <param name="keys">The keys of the document types.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The rules by document type key; document types without stored rules are left out.</returns>
    Task<IReadOnlyDictionary<Guid, DocTypeRuleSet>> GetManyAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct);

    /// <summary>
    /// Gets every stored set, read from the database: this is not cached.
    /// </summary>
    /// <remarks>
    /// A stored row that cannot be read is null here, unlike with <see cref="GetAsync"/>, and is not logged: the caller
    /// decides what that means.
    /// </remarks>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The rules by document type key; null for rules that cannot be read.</returns>
    Task<IReadOnlyDictionary<Guid, DocTypeRuleSet?>> GetAllAsync(CancellationToken ct);

    /// <summary>
    /// Stores the rules of a document type, replacing the stored ones. An empty set removes them.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="rules">The rules.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct);

    /// <summary>
    /// Removes the rules of a document type, if any.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task DeleteAsync(Guid documentTypeKey, CancellationToken ct);
}
