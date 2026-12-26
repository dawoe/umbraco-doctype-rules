// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Tests.Common.Testing;
using Umbraco.Cms.Tests.Integration.Testing;

namespace Umbraco.Community.DocTypeRules.Integration.Tests;

/// <summary>
/// Base of the tests that run on a booted Umbraco with the package composed in. Each test gets a new database, and the
/// runtime is started, so the package's migration handler creates the rules table as on a site.
/// </summary>
[UmbracoTest(Database = UmbracoTestOptions.Database.NewSchemaPerTest, Boot = true)]
internal abstract class DocTypeRulesTestBase : UmbracoIntegrationTest
{
    /// <summary>
    /// Composes the package the way a site does: the test host discovers composers but does not run them, so the
    /// composers Umbraco's type loader finds in the package assemblies are run here.
    /// </summary>
    /// <param name="builder">The Umbraco builder of the test host.</param>
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);

        DocTypeRulesTestSetup.UseSiteCaching(builder);

        IEnumerable<Type> packageComposers = builder.TypeLoader
            .GetTypes<IComposer>()
            .Where(type => type.Namespace?.StartsWith("Umbraco.Community.DocTypeRules", StringComparison.Ordinal) == true);

        foreach (Type composerType in packageComposers)
        {
            ((IComposer)Activator.CreateInstance(composerType, nonPublic: true)!).Compose(builder);
        }
    }
}
