// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core;

/// <summary>
/// Constants shared by the Doctype Rules projects.
/// </summary>
internal static class DocTypeRulesConstants
{
    /// <summary>
    /// The package name, also the folder of the client bundle below <c>App_Plugins</c>.
    /// </summary>
    public const string PackageName = "DocTypeRules";

    /// <summary>
    /// The name of the Management API, also the name of its OpenAPI document.
    /// </summary>
    public const string ApiName = "doctype-rules";

    /// <summary>
    /// The route of the Management API, below the backoffice path (<c>/umbraco</c>).
    /// </summary>
    public const string ApiRoute = "doctyperules/api/v{version:apiVersion}";

    /// <summary>
    /// The group of the operations in the OpenAPI document.
    /// </summary>
    public const string ApiGroupName = "Doctype Rules";
}
