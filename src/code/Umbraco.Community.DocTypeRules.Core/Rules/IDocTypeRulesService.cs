// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The rules of document types, checked against the document types themselves.
/// </summary>
internal interface IDocTypeRulesService
{
    /// <summary>
    /// Gets the rules stored on a document type.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>
    /// The rules and their warnings, or null when the document type does not exist. A document type without stored
    /// rules has an empty set.
    /// </returns>
    Task<(DocTypeRuleSet Rules, IReadOnlyList<RuleWarning> Warnings)?> GetAsync(Guid documentTypeKey, CancellationToken ct);

    /// <summary>
    /// Replaces the rules of a document type. Property and container rules must belong to the document type itself, not
    /// to a composition, and an element type has no document rules.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    /// <param name="rules">The rules; they are stored with the current schema version.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The result.</returns>
    Task<SaveRulesResult> SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct);

    /// <summary>
    /// Gets the rules that apply to content of several document types, with those of their compositions.
    /// </summary>
    /// <param name="documentTypeKeys">The keys of the document types.</param>
    /// <param name="userGroupAliases">
    /// The aliases of the user groups of the user. Reserved for the rules per user group; not used yet.
    /// </param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The effective rules per document type; unknown document types are left out.</returns>
    Task<IReadOnlyList<EffectiveRules>> GetEffectiveAsync(
        IReadOnlyCollection<Guid> documentTypeKeys,
        IReadOnlyCollection<string> userGroupAliases,
        CancellationToken ct);
}
