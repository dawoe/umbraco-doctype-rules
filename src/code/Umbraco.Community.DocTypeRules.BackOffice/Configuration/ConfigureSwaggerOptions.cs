// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Api.Management.OpenApi;
using Umbraco.Community.DocTypeRules.BackOffice.Models;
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
        options.DocumentFilter<OptionalRulesDocumentFilter>();
    }

    /// <summary>
    /// Adds the backoffice security requirement (and the 401/403 responses) to the operations of this API only.
    /// </summary>
    private sealed class SecurityRequirementsOperationFilter : BackOfficeSecurityRequirementsOperationFilterBase
    {
        /// <inheritdoc />
        protected override string ApiName => DocTypeRulesConstants.ApiName;
    }

    /// <summary>
    /// Makes the rules that are left out when they are off optional. Umbraco's Management API adds a schema filter to
    /// every document that requires all non-nullable properties; a document filter runs after all schema filters.
    /// </summary>
    private sealed class OptionalRulesDocumentFilter : IDocumentFilter
    {
        // A section model that gets a member that is left out when it is off belongs in this list.
        private static readonly Type[] SectionModels =
        [
            typeof(DocumentRulesModel),
            typeof(PropertyRulesModel),
            typeof(ContainerRulesModel),
            typeof(EffectivePropertyRulesModel),
            typeof(EffectiveContainerRulesModel),
            typeof(EffectiveConditionModel),
        ];

        /// <inheritdoc />
        public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
        {
            foreach (Type model in SectionModels)
            {
                if (context.SchemaRepository.TryLookupByType(model, out OpenApiSchemaReference? reference)
                    && reference.Reference.Id is { } id
                    && swaggerDoc.Components?.Schemas?[id].Required is { } required)
                {
                    foreach (PropertyInfo property in model.GetProperties()
                        .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition == JsonIgnoreCondition.WhenWritingDefault))
                    {
                        required.Remove(JsonNamingPolicy.CamelCase.ConvertName(property.Name));
                    }
                }
            }
        }
    }
}
