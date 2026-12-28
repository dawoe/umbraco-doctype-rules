// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Community.DocTypeRules.BackOffice.Models;

namespace Umbraco.Community.DocTypeRules.BackOffice.Controllers;

/// <summary>
/// Gets the user groups, so that whoever edits a document type can pick the groups of a rule without access to the
/// Users section.
/// </summary>
/// <param name="userGroupService">Umbraco's user groups.</param>
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicies.TreeAccessDocumentTypes)]
internal sealed class GetUserGroupsController(IUserGroupService userGroupService) : DocTypeRulesControllerBase
{
    /// <summary>
    /// Gets all user groups, ordered by name.
    /// </summary>
    /// <returns>The alias and name of each group.</returns>
    [HttpGet("user-groups")]
    [MapToApiVersion("1.0")]
    [ProducesResponseType(typeof(UserGroupsResponseModel), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUserGroups()
    {
        PagedModel<IUserGroup> groups = await userGroupService.GetAllAsync(0, int.MaxValue);
        return this.Ok(new UserGroupsResponseModel
        {
            Items =
            [
                .. groups.Items
                    .Select(group => new UserGroupModel { Alias = group.Alias, Name = group.Name ?? group.Alias })
                    .OrderBy(group => group.Name, StringComparer.OrdinalIgnoreCase),
            ],
        });
    }
}
