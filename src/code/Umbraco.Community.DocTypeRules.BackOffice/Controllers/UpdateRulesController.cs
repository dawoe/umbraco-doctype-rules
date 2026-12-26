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
/// Replaces the rules of a document type.
/// </summary>
/// <param name="rulesService">The rules service.</param>
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicies.TreeAccessDocumentTypes)]
internal sealed class UpdateRulesController(IDocTypeRulesService rulesService)
    : DocTypeRulesControllerBase
{
    /// <summary>
    /// Replaces the rules of the document type with the given key.
    /// </summary>
    /// <param name="key">The key of the document type.</param>
    /// <param name="request">The request body.</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The stored rules, or problem details.</returns>
    [HttpPut("document-type/{key:guid}")]
    [MapToApiVersion("1.0")]
    [ProducesResponseType(typeof(RulesResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateRules(Guid key, UpdateRulesRequestModel request, CancellationToken cancellationToken)
    {
        DocTypeRuleSet rules = RuleModelMapper.ToRules(request.Rules);
        SaveRulesResult result = await rulesService.SaveAsync(key, rules, cancellationToken);

        if (result.Status == SaveRulesStatus.Invalid)
        {
            return this.ProblemResult(StatusCodes.Status400BadRequest, "Invalid rules", string.Join(' ', result.Errors));
        }

        // Read back: what is stored can differ from what was sent, as a set without data is removed.
        var stored = result.Status == SaveRulesStatus.Saved ? await rulesService.GetAsync(key, cancellationToken) : null;

        return stored is { } found
            ? this.Ok(RuleModelMapper.ToResponse(found.Rules, result.Warnings))
            : this.DocumentTypeNotFound();
    }
}
