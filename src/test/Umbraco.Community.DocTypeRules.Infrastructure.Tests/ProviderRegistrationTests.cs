// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.Filters;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Conditions;
using Umbraco.Community.DocTypeRules.Infrastructure.Groups;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Persistence.Sqlite;
using Umbraco.Community.DocTypeRules.Persistence.SqlServer;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests;

/// <summary>
/// Tests for the database providers, their composers and the provider selector.
/// </summary>
internal sealed class ProviderRegistrationTests
{
    private static readonly TestCaseData[] Providers =
    [
        new TestCaseData(new SqliteRulesDatabaseProvider(), "Microsoft.Data.Sqlite", "Data Source=:memory:").SetArgDisplayNames("Sqlite"),
        new TestCaseData(new SqlServerRulesDatabaseProvider(), "Microsoft.Data.SqlClient", "Server=localhost;Database=x").SetArgDisplayNames("SqlServer"),
    ];

    /// <summary>
    /// Provider reports its name migrations assembly and history table.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <param name="providerName">The provider name.</param>
    /// <param name="connectionString">The connection string.</param>
    [TestCaseSource(nameof(Providers))]
    public void Provider_reports_its_name_migrations_assembly_and_history_table(
        IRulesDatabaseProvider provider,
        string providerName,
        string connectionString)
    {
        var options = new DbContextOptionsBuilder<DocTypeRulesDbContext>();

        provider.ConfigureDbContext(options, connectionString);

        RelationalOptionsExtension relational = options.Options.Extensions.OfType<RelationalOptionsExtension>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(provider.ProviderName, Is.EqualTo(providerName));
            Assert.That(relational.MigrationsAssembly, Is.EqualTo(provider.GetType().Assembly.GetName().Name));
            Assert.That(relational.MigrationsHistoryTableName, Is.EqualTo("__docTypeRulesMigrations"));
        });
    }

    /// <summary>
    /// SQLite composer registers the provider.
    /// </summary>
    [Test]
    public void Sqlite_composer_registers_the_provider() =>
        AssertComposerRegisters<SqliteRulesDatabaseProvider>(new SqlitePersistenceComposer());

    /// <summary>
    /// SQL Server composer registers the provider.
    /// </summary>
    [Test]
    public void SqlServer_composer_registers_the_provider() =>
        AssertComposerRegisters<SqlServerRulesDatabaseProvider>(new SqlServerPersistenceComposer());

    /// <summary>
    /// Selector returns the provider for a name ignoring case.
    /// </summary>
    /// <param name="providerName">The provider name.</param>
    [TestCase("Microsoft.Data.Sqlite")]
    [TestCase("MICROSOFT.DATA.SQLITE")]
    public void Selector_returns_the_provider_for_a_name_ignoring_case(string providerName)
    {
        var sqlite = new SqliteRulesDatabaseProvider();
        var selector = new RulesDatabaseProviderSelector([sqlite, new SqlServerRulesDatabaseProvider()]);

        Assert.That(selector.Select(providerName), Is.SameAs(sqlite));
    }

    /// <summary>
    /// Selector returns null for an unknown name.
    /// </summary>
    /// <param name="providerName">The provider name.</param>
    [TestCase("Unknown")]
    [TestCase("")]
    [TestCase(null)]
    public void Selector_returns_null_for_an_unknown_name(string? providerName)
    {
        var selector = new RulesDatabaseProviderSelector([new SqliteRulesDatabaseProvider()]);

        Assert.That(selector.Select(providerName), Is.Null);
    }

    /// <summary>
    /// Selector prefers the last registered provider.
    /// </summary>
    [Test]
    public void Selector_prefers_the_last_registered_provider()
    {
        var last = new SqliteRulesDatabaseProvider();
        var selector = new RulesDatabaseProviderSelector([new SqliteRulesDatabaseProvider(), last]);

        Assert.That(selector.Select("Microsoft.Data.Sqlite"), Is.SameAs(last));
    }

    /// <summary>
    /// The infrastructure composer registers the contributors and the warning providers of the user group rules, of conditional display and of conditional mandatory, in that order.
    /// </summary>
    [Test]
    public void Infrastructure_composer_registers_the_contributors_and_warning_providers()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Mock.Of<IPropertyValidationService>());
        var builder = new Mock<IUmbracoBuilder>();
        builder.SetupGet(b => b.Services).Returns(services);
        builder.Setup(b => b.WithCollectionBuilder<ContentTypeFilterCollectionBuilder>()).Returns(new ContentTypeFilterCollectionBuilder());

        new InfrastructureComposer().Compose(builder.Object);

        Assert.That(
            services.Where(d => d.ServiceType == typeof(IEffectiveRulesContributor)).Select(d => d.ImplementationType),
            Is.EqualTo(new[] { typeof(GroupRulesContributor), typeof(ShowWhenContributor), typeof(MandatoryWhenContributor) }));
        Assert.That(
            services.Where(d => d.ServiceType == typeof(IRuleWarningProvider)).Select(d => d.ImplementationType),
            Is.EqualTo(new[] { typeof(GroupRulesWarningProvider), typeof(ShowWhenWarningProvider), typeof(MandatoryWhenWarningProvider) }));
    }

    private static void AssertComposerRegisters<TProvider>(IComposer composer)
    {
        var services = new ServiceCollection();
        var builder = new Mock<IUmbracoBuilder>();
        builder.SetupGet(b => b.Services).Returns(services);

        composer.Compose(builder.Object);

        Assert.That(
            services.Where(d => d.ServiceType == typeof(IRulesDatabaseProvider)).Select(d => d.ImplementationType),
            Is.EqualTo(new[] { typeof(TProvider) }));
    }
}
