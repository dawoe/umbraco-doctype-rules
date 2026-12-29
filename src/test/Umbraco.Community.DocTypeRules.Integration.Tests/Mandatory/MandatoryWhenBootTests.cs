// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Packaging;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Infrastructure.Migrations;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests a site that starts on an empty database with a package that publishes a page in its migration, as a starter kit
/// does. The rules table is not there yet at that time.
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenBootTests : DocTypeRulesTestBase
{
    private readonly Mock<ILogger<ConditionalMandatoryRules>> logger = new();
    private readonly BootRecord record = new();

    /// <summary>
    /// The page is published and the rules are not asked for, which would fail and log an error for every page.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_package_migration_can_publish_before_the_rules_table_exists()
    {
        Assert.Multiple(() =>
        {
            Assert.That(this.GetRequiredService<IRuntimeState>().Level, Is.EqualTo(RuntimeLevel.Run));
            Assert.That(this.record.Result, Is.EqualTo(PublishResultType.SuccessPublish));
            Assert.That(this.record.SiteWasStarted, Is.False, "The migration ran after the package's start.");
            Assert.That(this.GetRequiredService<RulesStartupState>().IsStarted, Is.True);
            Assert.That(this.GetRequiredService<IContentService>().GetRootContent().Select(page => page.Published), Is.EqualTo(new[] { true }));
            Assert.That(this.Errors(), Is.Empty);
        });

        // An error does arrive here, so the absence above says something.
        var unreadable = Guid.NewGuid();
        await using (DocTypeRulesDbContext dbContext =
            await this.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync())
        {
            dbContext.Records.Add(new DocTypeRulesRecord { DocumentTypeKey = unreadable, SchemaVersion = 1, Rules = "{not json", Updated = DateTime.UtcNow });
            await dbContext.SaveChangesAsync();
        }

        this.GetRequiredService<DocTypeRulesCache>().Clear(unreadable);
        IContentService contentService = this.GetRequiredService<IContentService>();
        Assert.That(contentService.Publish(contentService.GetRootContent().Single(), ["*"]).Success, Is.True);
        Assert.That(this.Errors().Single(), Does.Contain(unreadable.ToString()));
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        builder.PackageMigrationPlans().Add<StarterKitPlan>();
        builder.Services.AddSingleton(this.record);
        builder.Services.AddSingleton(this.logger.Object);
    }

    private string?[] Errors() =>
    [
        .. this.logger.Invocations
            .Where(call => call.Arguments.Count > 0 && call.Arguments[0] is LogLevel.Error)
            .Select(call => call.Arguments[2]?.ToString()),
    ];

    /// <summary>
    /// What the migration saw.
    /// </summary>
    internal sealed class BootRecord
    {
        /// <summary>
        /// Gets or sets the answer to the publish.
        /// </summary>
        public PublishResultType? Result { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the package counted the site as started, after which its table exists.
        /// </summary>
        public bool SiteWasStarted { get; set; }
    }

    /// <summary>
    /// The plan of the starter kit. Hidden from Umbraco's type scan, which would run it in every test.
    /// </summary>
    [HideFromTypeFinder]
    internal sealed class StarterKitPlan() : PackageMigrationPlan("DTR test starter kit")
    {
        /// <inheritdoc />
        protected override void DefinePlan() => this.To<PublishPage>("published");
    }

    /// <summary>
    /// Creates a document type and publishes a page.
    /// </summary>
    /// <param name="context">The migration context.</param>
    /// <param name="contentTypes">The content type service.</param>
    /// <param name="contentService">The content service.</param>
    /// <param name="shortStrings">The short string helper.</param>
    /// <param name="startup">Tells whether the package started.</param>
    /// <param name="record">Gets what the migration saw.</param>
    [HideFromTypeFinder]
    internal sealed class PublishPage(
        IMigrationContext context,
        IContentTypeService contentTypes,
        IContentService contentService,
        IShortStringHelper shortStrings,
        RulesStartupState startup,
        BootRecord record) : AsyncMigrationBase(context)
    {
        /// <inheritdoc />
        protected override async Task MigrateAsync()
        {
            record.SiteWasStarted = startup.IsStarted;
            var type = new ContentType(shortStrings, -1) { Alias = "home", Name = "home", Icon = "icon-home", AllowedAsRoot = true };
            await contentTypes.CreateAsync(type, Constants.Security.SuperUserKey);
            var page = new Content("Home", Constants.System.Root, type);
            contentService.Save(page);
            record.Result = contentService.Publish(page, ["*"]).Result;
        }
    }
}
