// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The new rules of a document type.
/// </summary>
internal sealed class UpdateRulesRequestModel
{
    /// <summary>
    /// Gets or sets the rules, which replace the stored ones.
    /// </summary>
    [Required]
    public RuleSetModel Rules { get; set; } = null!;
}
