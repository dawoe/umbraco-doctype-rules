// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Measures what "mandatory when" adds to the publish of a page with its descendants, with the caches a site has. It asserts
/// nothing about time. Run it by name:
/// <c>dotnet test --filter "FullyQualifiedName~MandatoryWhenTimingTests"</c>.
/// </summary>
[TestFixture]
[Explicit("A measurement, not a check.")]
internal sealed class MandatoryWhenTimingTests : DocTypeRulesTestBase
{
    private const int Sections = 9;
    private const int PagesPerSection = 21;
    private const int OtherTypes = 40;
    private const int WarmUpRounds = 5;
    private const int Rounds = 9;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    /// <summary>
    /// Publishes a tree of 199 pages, each with a block list of three blocks, with a rule on a text in the block and without
    /// any rule on the site, and writes the times.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Publishing_a_tree()
    {
        ContentType element = await this.CreateTypeAsync("element", isElement: true);
        var blockList = new DataType(
            this.GetRequiredService<PropertyEditorCollection>()[Constants.PropertyEditors.Aliases.BlockList]!,
            this.GetRequiredService<IConfigurationEditorJsonSerializer>())
        {
            Name = "blocks",
            ConfigurationData = new Dictionary<string, object>
            {
                ["blocks"] = new[] { new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = element.Key } },
            },
        };
        Assert.That((await this.GetRequiredService<IDataTypeService>().CreateAsync(blockList, Constants.Security.SuperUserKey)).Success, Is.True);
        ContentType pageType = await this.CreateTypeAsync("page", blocks: blockList);
        for (int i = 0; i < OtherTypes; i++)
        {
            await this.CreateTypeAsync($"other{i}");
        }

        IContent root = this.SavePage(pageType, element, Constants.System.Root);
        for (int section = 0; section < Sections; section++)
        {
            IContent parent = this.SavePage(pageType, element, root.Id);
            for (int page = 0; page < PagesPerSection; page++)
            {
                this.SavePage(pageType, element, parent.Id);
            }
        }

        // Alternating, because everything gets faster while the test runs. The first rounds are not counted for that reason.
        List<double> without = [];
        List<double> with = [];
        for (int round = -WarmUpRounds; round < Rounds; round++)
        {
            foreach (bool withRule in new[] { false, true })
            {
                await this.SaveRulesAsync(element, withRule);
                double time = this.Publish(root.Id);
                if (round >= 0)
                {
                    (withRule ? with : without).Add(time);
                }
            }
        }

        await TestContext.Progress.WriteLineAsync($"TIMING without a rule: {Summary(without)}; with one: {Summary(with)}");
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        DocTypeRulesTestSetup.UseRepositoryCaching(builder);
    }

    private static string Summary(List<double> times)
    {
        double[] ordered = [.. times.Order()];
        return $"median {ordered[ordered.Length / 2]:F0} ms ({ordered[0]:F0} to {ordered[^1]:F0})";
    }

    private double Publish(int rootId)
    {
        // As one request.
        this.GetRequiredService<AppCaches>().RequestCache.Clear();
        IContent root = this.ContentService.GetById(rootId)!;
        var watch = Stopwatch.StartNew();
        PublishResult[] results = [.. this.ContentService.PublishBranch(root, PublishBranchFilter.All, ["*"])];
        watch.Stop();
        Assert.That(results, Has.Length.EqualTo(1 + (Sections * (PagesPerSection + 1))));
        Assert.That(results.All(result => result.Success), Is.True);
        return watch.Elapsed.TotalMilliseconds;
    }

    // Without the rule, the site has no such rule at all.
    private async Task SaveRulesAsync(ContentType element, bool withRule)
    {
        var rules = new DocTypeRuleSet();
        if (withRule)
        {
            rules.Properties[element.PropertyTypes.Single(p => p.Alias == "text0").Key] = new PropertyRules
            {
                MandatoryWhen =
                [
                    new()
                    {
                        Trigger = element.PropertyTypes.Single(p => p.Alias == "toggle").Key,
                        Comparison = ConditionComparison.Equals,
                        Value = "true",
                    },
                ],
            };
        }

        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(element.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
    }

    private IContent SavePage(ContentType type, ContentType element, int parentId)
    {
        var page = new Content("Page", parentId, type);
        page.SetValue("toggle", 1);
        page.SetValue("text0", "filled");
        page.SetValue(
            "blocks",
            TestBlock.Value(
                Constants.PropertyEditors.Aliases.BlockList,
                [.. Enumerable.Range(0, 3).Select(_ => new TestBlock(element, new("toggle", "1"), new("text0", "filled")))]));
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    // A type with a toggle and five texts.
    private async Task<ContentType> CreateTypeAsync(string alias, bool isElement = false, DataType? blocks = null)
    {
        var shortStringHelper = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStringHelper, -1)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            IsElement = isElement,
            AllowedAsRoot = !isElement,
        };
        Add("toggle", Constants.PropertyEditors.Aliases.Boolean, Constants.DataTypes.Guids.CheckboxGuid, ValueStorageType.Integer);
        for (int i = 0; i < 5; i++)
        {
            Add($"text{i}", Constants.PropertyEditors.Aliases.TextBox, Constants.DataTypes.Guids.TextstringGuid, ValueStorageType.Nvarchar);
        }

        if (blocks is not null)
        {
            Add("blocks", blocks.EditorAlias, blocks.Key, ValueStorageType.Ntext);
        }

        var created = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());
        return type;

        void Add(string property, string editor, Guid dataType, ValueStorageType storage) =>
            Assert.That(
                type.AddPropertyType(
                    new PropertyType(shortStringHelper, editor, storage) { Alias = property, Name = property, DataTypeKey = dataType },
                    "content",
                    "Content"),
                Is.True);
    }
}
