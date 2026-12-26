// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Controllers;

/// <summary>
/// Gets the rules of a document type.
/// </summary>
/// <param name="rulesService">The rules service.</param>
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicies.TreeAccessDocumentTypes)]
internal sealed class GetRulesController(IDocTypeRulesService rulesService)
    : DocTypeRulesControllerBase
{
    /// <summary>
    /// Gets the rules of the document type with the given key.
    /// </summary>
    /// <param name="key">The key of the document type.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The rules, or problem details.</returns>
    [HttpGet("document-type/{key:guid}")]
    [MapToApiVersion("1.0")]
    [ProducesResponseType(typeof(RulesResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRules(Guid key, CancellationToken cancellationToken)
    {
        var result = await rulesService.GetAsync(key, cancellationToken);

        return result is { } found
            ? this.Ok(RuleModelMapper.ToResponse(found.Rules, found.Warnings))
            : this.DocumentTypeNotFound();
    }
}
