// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// A user group a rule can name.
/// </summary>
internal sealed class UserGroupModel
{
    /// <summary>
    /// Gets or sets the alias, which is what a rule stores.
    /// </summary>
    public required string Alias { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public required string Name { get; set; }
}
