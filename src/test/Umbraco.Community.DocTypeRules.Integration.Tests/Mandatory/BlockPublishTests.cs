// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentEditing;
using Umbraco.Cms.Core.Models.ContentEditing.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests a page in two languages with a shared block list. A block has a toggle, a text that is mandatory while the toggle
/// is on, and a text that is always mandatory, which shows how Umbraco itself numbers the blocks.
/// </summary>
[TestFixture]
internal sealed class BlockPublishTests : DocTypeRulesTestBase
{
    private const string English = "en-US";
    private const string Danish = "da-DK";

    private ContentType element = null!;
    private ContentType pageType = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    /// <summary>
    /// Creates the language, the types and the rule.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreateTypesAsync()
    {
        Assert.That(
            (await this.GetRequiredService<ILanguageService>()
                .CreateAsync(new LanguageBuilder().WithCultureInfo(Danish).Build(), Constants.Security.SuperUserKey)).Success,
            Is.True);

        IShortStringHelper shortStrings = this.GetRequiredService<IShortStringHelper>();
        PropertyType Property(string alias, string editor, Guid dataType, ValueStorageType storage, bool mandatory = false) =>
            new(shortStrings, editor, storage) { Alias = alias, Name = alias, DataTypeKey = dataType, Mandatory = mandatory };

        this.element = new ContentType(shortStrings, -1) { Alias = "element", Name = "element", Icon = "icon-document", IsElement = true };
        PropertyType toggle = Property("toggle", Constants.PropertyEditors.Aliases.Boolean, Constants.DataTypes.Guids.CheckboxGuid, ValueStorageType.Integer);
        PropertyType text = Property("text", Constants.PropertyEditors.Aliases.TextBox, Constants.DataTypes.Guids.TextstringGuid, ValueStorageType.Nvarchar);
        PropertyType always = Property("always", Constants.PropertyEditors.Aliases.TextBox, Constants.DataTypes.Guids.TextstringGuid, ValueStorageType.Nvarchar, true);
        foreach (PropertyType property in new[] { toggle, text, always })
        {
            Assert.That(this.element.AddPropertyType(property, "content", "Content"), Is.True);
        }

        await this.CreateAsync(this.element);

        var dataType = new DataType(
            this.GetRequiredService<PropertyEditorCollection>()[Constants.PropertyEditors.Aliases.BlockList]!,
            this.GetRequiredService<IConfigurationEditorJsonSerializer>())
        {
            Name = "blocks",
            ConfigurationData = new Dictionary<string, object>
            {
                ["blocks"] = new[] { new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = this.element.Key } },
            },
        };
        Assert.That((await this.GetRequiredService<IDataTypeService>().CreateAsync(dataType, Constants.Security.SuperUserKey)).Success, Is.True);

        this.pageType = new ContentType(shortStrings, -1)
        {
            Alias = "page",
            Name = "page",
            Icon = "icon-document",
            AllowedAsRoot = true,
            Variations = ContentVariation.Culture,
        };
        Assert.That(
            this.pageType.AddPropertyType(
                Property("blocks", Constants.PropertyEditors.Aliases.BlockList, dataType.Key, ValueStorageType.Ntext),
                "content",
                "Content"),
            Is.True);
        await this.CreateAsync(this.pageType);

        var rules = new DocTypeRuleSet();
        rules.Properties[text.Key] = new PropertyRules
        {
            MandatoryWhen = [new() { Trigger = toggle.Key, Comparison = ConditionComparison.Equals, Value = "true" }],
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(this.element.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
    }

    /// <summary>
    /// The validation the backoffice asks for gives the empty text the block number that Umbraco gives the other text,
    /// with a block before it that is not exposed.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task The_path_has_the_block_number_of_Umbraco()
    {
        var model = new ContentCreateModel
        {
            ContentTypeKey = this.pageType.Key,
            ParentKey = Constants.System.RootKey,
            Variants = [new VariantModel { Culture = English, Name = "Home" }, new VariantModel { Culture = Danish, Name = "Hjem" }],
            Properties =
            [
                new PropertyValueModel
                {
                    Alias = "blocks",
                    Value = this.Blocks((string.Empty, string.Empty, false), ("filled", "filled", true), (string.Empty, string.Empty, true)),
                },
            ],
        };

        Attempt<ContentValidationResult, ContentEditingOperationStatus> answer =
            await this.GetRequiredService<IContentEditingService>().ValidateCreateAsync(model, Constants.Security.SuperUserKey);

        Assert.That(answer.Status, Is.EqualTo(ContentEditingOperationStatus.PropertyValidationError));
        Assert.That(
            answer.Result.ValidationErrors.Select(error => error.JsonPath),
            Is.EquivalentTo(new[] { ".contentData[1].values[1].value", ".contentData[1].values[2].value" }));
    }

    /// <summary>
    /// The invariant text in a block goes live with the default language, not with the other one, and stops only the first.
    /// </summary>
    [Test]
    public void An_empty_text_in_a_block_refuses_the_default_language()
    {
        IContent page = new Content("Home", Constants.System.Root, this.GetRequiredService<IContentTypeService>().Get(this.pageType.Key)!);
        page.SetCultureName("Home", English);
        page.SetCultureName("Hjem", Danish);
        page.SetValue("blocks", this.Blocks(("filled", "filled", true)));
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        Assert.That(this.ContentService.Publish(page, [English, Danish]).Success, Is.True);

        page = this.ContentService.GetById(page.Id)!;
        page.SetValue("blocks", page.GetValue<string>("blocks")!.Replace("\"alias\":\"text\",\"value\":\"filled\"", "\"alias\":\"text\",\"value\":\"\"", StringComparison.Ordinal));
        Assert.That(this.ContentService.Save(page).Success, Is.True);

        PublishResult refused = this.ContentService.Publish(page, [English]);
        Assert.That(refused.Result, Is.EqualTo(PublishResultType.FailedPublishContentInvalid));
        Assert.That(refused.InvalidProperties?.Select(p => p.Alias), Is.EqualTo(new[] { "blocks" }));

        page = this.ContentService.GetById(page.Id)!;
        Assert.That(this.ContentService.Publish(page, [Danish]).Success, Is.True);
        string live = this.ContentService.GetById(page.Id)!.GetValue<string>("blocks", published: true)!;
        using var json = JsonDocument.Parse(live);
        Assert.That(
            json.RootElement.GetProperty("contentData")[0].GetProperty("values").EnumerateArray()
                .Single(value => value.GetProperty("alias").GetString() == "text").GetProperty("value").GetString(),
            Is.EqualTo("filled"));
    }

    private async Task CreateAsync(ContentType type)
    {
        Attempt<ContentTypeOperationStatus> created =
            await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());
    }

    private string Blocks(params (string Text, string Always, bool Exposed)[] blocks)
    {
        var keyed = blocks.Select(block => (Key: Guid.NewGuid(), block.Text, block.Always, block.Exposed)).ToArray();
        return JsonSerializer.Serialize(new
        {
            layout = new Dictionary<string, object>
            {
                [Constants.PropertyEditors.Aliases.BlockList] = keyed.Select(block => new { contentKey = block.Key }),
            },
            contentData = keyed.Select(block => new
            {
                key = block.Key,
                contentTypeKey = this.element.Key,
                values = new object[]
                {
                    new { alias = "toggle", value = "1" },
                    new { alias = "text", value = block.Text },
                    new { alias = "always", value = block.Always },
                },
            }),
            settingsData = Array.Empty<object>(),
            expose = keyed.Where(block => block.Exposed).Select(block => new { contentKey = block.Key, culture = (string?)null, segment = (string?)null }),
        });
    }
}
