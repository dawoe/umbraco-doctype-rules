// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Api.Common.Attributes;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Web.Common.Routing;
using Umbraco.Community.DocTypeRules.Core;

namespace Umbraco.Community.DocTypeRules.BackOffice.Controllers;

/// <summary>
/// Base of the Doctype Rules Management API controllers: routed under <c>/umbraco/doctyperules/api/v{version}</c>, part
/// of the package's own OpenAPI document and protected by the backoffice authentication (the
/// <see cref="ManagementApiControllerBase"/> requires a signed-in backoffice user).
/// </summary>
[BackOfficeRoute(DocTypeRulesConstants.ApiRoute)]
[MapToApi(DocTypeRulesConstants.ApiName)]
[ApiExplorerSettings(GroupName = DocTypeRulesConstants.ApiGroupName)]
internal abstract class DocTypeRulesControllerBase : ManagementApiControllerBase
{
    /// <summary>
    /// Creates a result with problem details.
    /// </summary>
    /// <param name="status">The status code.</param>
    /// <param name="title">The title.</param>
    /// <param name="detail">The detail.</param>
    /// <returns>The result.</returns>
    protected IActionResult ProblemResult(int status, string title, string detail) =>
        this.StatusCode(status, new ProblemDetails { Title = title, Detail = detail, Status = status, Type = "Error" });

    /// <summary>
    /// Creates the 404 result of an unknown document type.
    /// </summary>
    /// <returns>The result.</returns>
    protected IActionResult DocumentTypeNotFound() =>
        this.ProblemResult(StatusCodes.Status404NotFound, "Document type not found", "The document type does not exist.");
}
