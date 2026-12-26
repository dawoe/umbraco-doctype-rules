// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;
using Umbraco.Cms.Api.Common.OpenApi;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;

namespace Umbraco.Community.DocTypeRules.BackOffice.Configuration;

/// <summary>
/// Gives the package's operations stable OpenAPI operation IDs: the action method name in camel case (for example
/// <c>getRules</c>), which becomes the function name in the generated client, so it does not change when a route does.
/// Umbraco's own handler only handles controllers in <c>Umbraco.Cms.Api</c> namespaces.
/// </summary>
internal sealed class DocTypeRulesOperationIdHandler : IOperationIdHandler
{
    /// <inheritdoc />
    public bool CanHandle(ApiDescription apiDescription) =>
        apiDescription.ActionDescriptor is ControllerActionDescriptor descriptor
        && descriptor.ControllerTypeInfo.IsSubclassOf(typeof(DocTypeRulesControllerBase));

    /// <inheritdoc />
    public string Handle(ApiDescription apiDescription) =>
        JsonNamingPolicy.CamelCase.ConvertName(((ControllerActionDescriptor)apiDescription.ActionDescriptor).ActionName);
}
