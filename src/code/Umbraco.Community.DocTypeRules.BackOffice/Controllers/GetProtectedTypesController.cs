// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
using Umbraco.Community.DocTypeRules.Core.Protection;

namespace Umbraco.Community.DocTypeRules.BackOffice.Controllers;

/// <summary>
/// Gets the document types that have a protection rule, so that the backoffice does not have to look at pages when
/// there are none.
/// </summary>
/// <param name="types">Answers which document types have a rule.</param>
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicies.SectionAccessContent)]
internal sealed class GetProtectedTypesController(IProtectedTypesProvider types) : DocTypeRulesControllerBase
{
    /// <summary>
    /// Gets the document types that have a protection rule.
    /// </summary>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The keys of the document types per rule.</returns>
    [HttpGet("protected-types")]
    [MapToApiVersion("1.0")]
    [ProducesResponseType(typeof(ProtectedTypesResponseModel), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProtectedTypes(CancellationToken cancellationToken)
    {
        ProtectedTypes protectedTypes = await types.GetAsync(cancellationToken);
        return this.Ok(new ProtectedTypesResponseModel { PreventUnpublish = [.. protectedTypes.PreventUnpublish], PreventDelete = [.. protectedTypes.PreventDelete] });
    }
}
