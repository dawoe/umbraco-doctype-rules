// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Options;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Tests.Common.Testing;
using Umbraco.Cms.Tests.Integration.Testing;

namespace Umbraco.Community.DocTypeRules.Integration.Tests;

/// <summary>
/// Smoke tests that boot Umbraco on SQLite with the package composed in.
/// </summary>
[TestFixture]
[UmbracoTest(Database = UmbracoTestOptions.Database.NewSchemaPerTest)]
internal sealed class PackageBootTests : UmbracoIntegrationTest
{
    /// <summary>
    /// Composes the package the way a site does: the test host discovers composers but does not run them, so the
    /// composers Umbraco's type loader finds in the package assemblies are run here.
    /// </summary>
    /// <param name="builder">The Umbraco builder of the test host.</param>
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);

        IEnumerable<Type> packageComposers = builder.TypeLoader
            .GetTypes<IComposer>()
            .Where(type => type.Namespace?.StartsWith("Umbraco.Community.DocTypeRules", StringComparison.Ordinal) == true);

        foreach (Type composerType in packageComposers)
        {
            ((IComposer)Activator.CreateInstance(composerType, nonPublic: true)!).Compose(builder);
        }
    }

    /// <summary>
    /// Tests that Umbraco boots to the run level.
    /// </summary>
    [Test]
    public void Umbraco_Boots_ToRunLevel()
    {
        var runtimeState = this.GetRequiredService<IRuntimeState>();

        Assert.That(runtimeState.Level, Is.EqualTo(RuntimeLevel.Run));
    }

    /// <summary>
    /// Tests that the package composers ran: the package's OpenAPI document is registered.
    /// </summary>
    [Test]
    public void Umbraco_Boots_WithThePackageOpenApiDocumentRegistered()
    {
        SwaggerGenOptions options = this.GetRequiredService<IOptions<SwaggerGenOptions>>().Value;

        Assert.That(options.SwaggerGeneratorOptions.SwaggerDocs.ContainsKey("doctype-rules"), Is.True);
    }
}
