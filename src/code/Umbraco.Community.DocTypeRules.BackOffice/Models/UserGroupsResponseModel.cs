// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// The user groups.
/// </summary>
internal sealed class UserGroupsResponseModel
{
    /// <summary>
    /// Gets or sets the user groups, ordered by name.
    /// </summary>
    public required IReadOnlyList<UserGroupModel> Items { get; set; }
}
