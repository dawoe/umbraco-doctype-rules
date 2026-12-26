// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using Microsoft.AspNetCore.Mvc.Controllers;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;

namespace Umbraco.Community.DocTypeRules.BackOffice.Configuration;

/// <summary>
/// Makes MVC use the package's controllers. MVC only finds public classes, and these are internal so the types they
/// work with do not have to be part of the package's public surface.
/// </summary>
internal sealed class DocTypeRulesControllerFeatureProvider : ControllerFeatureProvider
{
    /// <inheritdoc />
    protected override bool IsController(TypeInfo typeInfo) =>
        !typeInfo.IsAbstract && typeInfo.IsSubclassOf(typeof(DocTypeRulesControllerBase));
}
