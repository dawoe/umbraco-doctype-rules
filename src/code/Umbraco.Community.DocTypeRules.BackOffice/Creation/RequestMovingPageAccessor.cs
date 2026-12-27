// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Umbraco.Cms.Api.Management.Controllers.Document;
using Umbraco.Community.DocTypeRules.Core.Creation;

namespace Umbraco.Community.DocTypeRules.BackOffice.Creation;

/// <summary>
/// Reads the moving page from the current request: the id in the route of Umbraco's endpoint that moves a document.
/// </summary>
/// <remarks>
/// It compares the type of the controller and not the address, so a controller that is renamed in a later Umbraco
/// version breaks the build instead of making every move of a restricted page fail.
/// </remarks>
/// <param name="httpContextAccessor">Gives the current request.</param>
internal sealed class RequestMovingPageAccessor(IHttpContextAccessor httpContextAccessor) : IMovingPageAccessor
{
    /// <inheritdoc />
    public Guid? MovingPageKey =>
        httpContextAccessor.HttpContext is { } context
        && context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo == typeof(MoveDocumentController)
        && Guid.TryParse(context.GetRouteValue("id")?.ToString(), out Guid key)
            ? key
            : null;
}
