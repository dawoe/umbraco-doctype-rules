// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Controllers;

/// <summary>
/// Gets the rules that apply to content, for the current user.
/// </summary>
/// <param name="rulesService">The rules service.</param>
/// <param name="backOfficeSecurityAccessor">The current backoffice user.</param>
[ApiVersion("1.0")]
[Authorize(Policy = AuthorizationPolicies.SectionAccessContent)]
internal sealed class GetEffectiveRulesController(IDocTypeRulesService rulesService, IBackOfficeSecurityAccessor backOfficeSecurityAccessor)
    : DocTypeRulesControllerBase
{
    // Each key takes about 41 characters of the query string; IIS rejects more than 2048 by default.
    private const int MaximumKeys = 40;

    /// <summary>
    /// Gets the effective rules of several document types.
    /// </summary>
    /// <param name="keys">The keys of the document types, at most 40: more would make the URL too long for a server with default limits (IIS).</param>
    /// <param name="cancellationToken">The request's cancellation token.</param>
    /// <returns>The effective rules, or problem details.</returns>
    [HttpGet("effective")]
    [MapToApiVersion("1.0")]
    [ProducesResponseType(typeof(EffectiveRulesResponseModel), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetEffectiveRules([FromQuery(Name = "key")] Guid[]? keys, CancellationToken cancellationToken)
    {
        keys ??= [];
        if (keys.Length > MaximumKeys)
        {
            return this.ProblemResult(StatusCodes.Status400BadRequest, "Too many document types", $"At most {MaximumKeys} keys can be asked for at once.");
        }

        string[] userGroupAliases = [.. backOfficeSecurityAccessor.BackOfficeSecurity?.CurrentUser?.Groups.Select(g => g.Alias) ?? []];
        IReadOnlyList<EffectiveRules> rules = await rulesService.GetEffectiveAsync(keys, userGroupAliases, cancellationToken);

        return this.Ok(new EffectiveRulesResponseModel { Items = [.. rules.Select(RuleModelMapper.ToModel)] });
    }
}
