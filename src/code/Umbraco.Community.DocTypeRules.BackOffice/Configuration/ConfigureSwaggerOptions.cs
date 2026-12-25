// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Api.Management.OpenApi;
using Umbraco.Community.DocTypeRules.Core;

namespace Umbraco.Community.DocTypeRules.BackOffice.Configuration;

/// <summary>
/// Adds the package's OpenAPI document (<see cref="DocTypeRulesConstants.ApiName"/>) and marks its operations as
/// protected by Umbraco's backoffice security scheme.
/// </summary>
internal sealed class ConfigureSwaggerOptions : IConfigureOptions<SwaggerGenOptions>
{
    /// <inheritdoc />
    public void Configure(SwaggerGenOptions options)
    {
        options.SwaggerDoc(
            DocTypeRulesConstants.ApiName,
            new OpenApiInfo
            {
                Title = "Doctype Rules Management API",
                Version = "1.0",
                Description = "The rules configured on document types by Doctype Rules.",
            });

        options.OperationFilter<SecurityRequirementsOperationFilter>();
    }

    /// <summary>
    /// Adds the backoffice security requirement (and the 401/403 responses) to the operations of this API only.
    /// </summary>
    private sealed class SecurityRequirementsOperationFilter : BackOfficeSecurityRequirementsOperationFilterBase
    {
        /// <inheritdoc />
        protected override string ApiName => DocTypeRulesConstants.ApiName;
    }
}
