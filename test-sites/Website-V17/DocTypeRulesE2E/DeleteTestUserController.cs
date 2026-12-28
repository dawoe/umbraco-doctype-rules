// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

// TEST ONLY. Part of the test site for the E2E tests; never shipped in the Doctype Rules package.
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Api.Management.Routing;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Scoping;
using Umbraco.Cms.Web.Common.Authorization;

namespace Website_V17.DocTypeRulesE2E;

/// <summary>
/// Deletes a user that a test made. Umbraco's own API refuses to delete a user who has logged in, because the history
/// of the site refers to them. Only for administrators, and only for users whose name starts with the prefix of the tests.
/// </summary>
/// <param name="userService">Umbraco's users.</param>
/// <param name="scopeProvider">Umbraco's database scopes.</param>
[ApiVersion("1.0")]
[VersionedApiBackOfficeRoute("dtr-e2e/user")]
[Authorize(Policy = AuthorizationPolicies.RequireAdminAccess)]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class DeleteTestUserController(IUserService userService, IScopeProvider scopeProvider) : ManagementApiControllerBase
{
    private const string NamePrefix = "DTR E2E ";

    /// <summary>Deletes the user with the key, and what the site logged about them.</summary>
    /// <param name="id">The key of the user.</param>
    /// <returns>200; 404 when there is no such user, 403 when it is not a user of the tests.</returns>
    [HttpDelete("{id:guid}")]
    [MapToApiVersion("1.0")]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (await userService.GetAsync(id) is not { } user)
        {
            return this.NotFound();
        }

        if (user.Name?.StartsWith(NamePrefix, StringComparison.Ordinal) != true)
        {
            return this.StatusCode(StatusCodes.Status403Forbidden);
        }

        this.DeleteWithHistory(user);
        return this.Ok();
    }

    // The rows that Umbraco leaves, and that would keep the database from deleting the user.
    private void DeleteWithHistory(IUser user)
    {
        using IScope scope = scopeProvider.CreateScope();
        scope.Database.Execute("DELETE FROM umbracoLog WHERE userId = @0", user.Id);
        scope.Database.Execute("DELETE FROM umbracoUserData WHERE userKey = @0", user.Key);
        userService.Delete(user, true);
        scope.Complete();
    }
}
