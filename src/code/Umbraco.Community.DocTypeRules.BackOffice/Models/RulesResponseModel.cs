// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The rules of a document type and the warnings about them.
/// </summary>
internal sealed class RulesResponseModel
{
    /// <summary>
    /// Gets or sets the rules.
    /// </summary>
    public required RuleSetModel Rules { get; set; }

    /// <summary>
    /// Gets or sets the warnings.
    /// </summary>
    public required IReadOnlyList<RuleWarningModel> Warnings { get; set; }
}
