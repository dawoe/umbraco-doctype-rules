// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// The outcome of saving rules.
/// </summary>
internal enum SaveRulesStatus
{
    /// <summary>
    /// The rules are stored.
    /// </summary>
    Saved,

    /// <summary>
    /// The document type does not exist.
    /// </summary>
    DocumentTypeNotFound,

    /// <summary>
    /// The rules do not fit the document type; nothing is stored.
    /// </summary>
    Invalid,
}

/// <summary>
/// The result of saving rules.
/// </summary>
/// <param name="Status">The outcome.</param>
/// <param name="Errors">Why the rules are invalid; empty otherwise.</param>
/// <param name="Warnings">The warnings about the saved rules.</param>
internal sealed record SaveRulesResult(SaveRulesStatus Status, IReadOnlyList<string> Errors, IReadOnlyList<RuleWarning> Warnings);
