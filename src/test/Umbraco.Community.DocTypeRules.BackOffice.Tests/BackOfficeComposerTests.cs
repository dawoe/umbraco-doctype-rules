// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Core.DependencyInjection;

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
}
