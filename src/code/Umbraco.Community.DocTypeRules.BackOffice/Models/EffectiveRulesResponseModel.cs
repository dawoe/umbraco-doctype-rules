// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The effective rules of several document types.
/// </summary>
internal sealed class EffectiveRulesResponseModel
{
    /// <summary>
    /// Gets or sets the rules per document type; unknown document types are left out.
    /// </summary>
    public required IReadOnlyList<EffectiveRulesModel> Items { get; set; }
}
