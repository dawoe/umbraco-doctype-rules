// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Api.Common.OpenApi;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Community.DocTypeRules.BackOffice.Configuration;
using Umbraco.Community.DocTypeRules.BackOffice.Creation;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.BackOffice;

/// <summary>
/// Composer for the Doctype Rules back office: registers the Management API (controllers, OpenAPI document and
/// operation IDs) and what needs the current request.
/// </summary>
internal sealed class BackOfficeComposer : IComposer
{
    /// <inheritdoc />
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.ConfigureOptions<ConfigureSwaggerOptions>();
        builder.Services.AddSingleton<IOperationIdHandler, DocTypeRulesOperationIdHandler>();
        builder.Services
            .AddMvcCore()
            .ConfigureApplicationPartManager(manager => manager.FeatureProviders.Add(new DocTypeRulesControllerFeatureProvider()));

        // AddUnique and not AddSingleton: it replaces the default of the infrastructure composer, and when that one runs
        // later its TryAdd leaves this registration alone.
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddUnique<IMovingPageAccessor, RequestMovingPageAccessor>();
    }
}
