// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Filters;
using Umbraco.Community.DocTypeRules.BackOffice.Creation;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Infrastructure;

namespace Umbraco.Community.DocTypeRules.BackOffice.Tests;

/// <summary>
/// Tests for <see cref="BackOfficeComposer"/>.
/// </summary>
[TestFixture]
public sealed class BackOfficeComposerTests
{
    /// <summary>
    /// The composer registers the package's OpenAPI document.
    /// </summary>
    [Test]
    public void Compose_RegistersThePackageOpenApiDocument()
    {
        var services = new ServiceCollection();
        var builder = new Mock<IUmbracoBuilder>();
        builder.SetupGet(x => x.Services).Returns(services);

        new BackOfficeComposer().Compose(builder.Object);

        using ServiceProvider provider = services.BuildServiceProvider();
        SwaggerGenOptions options = provider.GetRequiredService<IOptions<SwaggerGenOptions>>().Value;
        Assert.Multiple(() =>
        {
            Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs.ContainsKey("doctype-rules"), Is.True);
            Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs["doctype-rules"].Title, Is.EqualTo("Doctype Rules Management API"));
        });
    }

    /// <summary>
    /// The accessor that reads the moving page from the request replaces the default of the infrastructure, whichever
    /// composer runs first. With the default, every move of a restricted page would count the page itself.
    /// </summary>
    /// <param name="infrastructureFirst">Whether the composer of the infrastructure runs first.</param>
    [Test]
    public void The_request_accessor_replaces_the_default_in_any_composer_order([Values] bool infrastructureFirst)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Mock.Of<IPropertyValidationService>());
        var builder = new Mock<IUmbracoBuilder>();
        builder.SetupGet(x => x.Services).Returns(services);
        builder.Setup(x => x.WithCollectionBuilder<ContentTypeFilterCollectionBuilder>()).Returns(new ContentTypeFilterCollectionBuilder());
        IComposer[] composers = infrastructureFirst
            ? [new InfrastructureComposer(), new BackOfficeComposer()]
            : [new BackOfficeComposer(), new InfrastructureComposer()];

        foreach (IComposer composer in composers)
        {
            composer.Compose(builder.Object);
        }

        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.That(provider.GetServices<IMovingPageAccessor>(), Is.EqualTo(new[] { provider.GetRequiredService<IMovingPageAccessor>() }));
        Assert.That(provider.GetRequiredService<IMovingPageAccessor>(), Is.TypeOf<RequestMovingPageAccessor>());
    }
}
