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
using Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests pages with blocks. Unless a test says otherwise, the page has two languages and a shared block list, and a block
/// has a toggle, a text that is mandatory while the toggle is on, and a text that is always mandatory, which shows how
/// Umbraco itself numbers the blocks.
/// </summary>
[TestFixture]
internal sealed class BlockPublishTests : DocTypeRulesTestBase
{
    private const string English = "en-US";
    private const string Danish = "da-DK";

    private ContentType element = null!;
    private DataType blockList = null!;
    private ContentType pageType = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private PagePublisher Publisher => new(this.ContentService, this.GetRequiredService<IContentPublishingService>());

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

        PropertyType always = this.Property("always", Constants.PropertyEditors.Aliases.TextBox, Constants.DataTypes.Guids.TextstringGuid);
        always.Mandatory = true;
        this.element = await this.CreateElementTypeAsync("element", ContentVariation.Nothing, always);
        this.blockList = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockList,
            new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = this.element.Key });
        this.pageType = await this.CreatePageTypeAsync("page", ContentVariation.Culture, this.blockList);
    }

    /// <summary>
    /// The validation the backoffice asks for gives the empty text the block number that Umbraco gives the other text,
    /// with a block before it that is not exposed.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task The_path_has_the_block_number_of_Umbraco()
    {
        string[] paths = await this.ValidateAsync(
            this.pageType,
            this.Blocks((string.Empty, string.Empty, false), ("filled", "filled", true), (string.Empty, string.Empty, true)));

        Assert.That(paths, Is.EquivalentTo(new[] { ".contentData[1].values[1].value", ".contentData[1].values[2].value" }));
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

    /// <summary>
    /// The path of a field in a block, in the value of a block in an area of a block grid, is the path Umbraco gives the
    /// other text in the same block.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_nested_path_is_composed_like_that_of_Umbraco()
    {
        ContentType outer = await this.CreateOuterTypeAsync(this.blockList);
        DataType grid = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockGrid,
            new BlockGridConfiguration.BlockGridBlockConfiguration { ContentElementTypeKey = outer.Key, AllowAtRoot = true, AllowInAreas = true });
        ContentType gridPage = await this.CreatePageTypeAsync("gridPage", ContentVariation.Nothing, grid);

        TestBlock empty = new(this.element, new("toggle", "1"), new("text", string.Empty), new("always", string.Empty));
        TestBlock filled = new(this.element, new("toggle", "1"), new("text", "filled"), new("always", "filled"));
        TestBlock inArea = new(outer, new TestBlockValue("nested", TestBlock.Value(Constants.PropertyEditors.Aliases.BlockList, filled, empty)));
        string value = TestBlock.Value(Constants.PropertyEditors.Aliases.BlockGrid, new TestBlock(outer) { Area = [inArea] });

        string[] paths = await this.ValidateAsync(gridPage, value);

        const string inner = ".contentData[1].values[0].value.contentData[1].values";
        Assert.That(paths, Is.EquivalentTo(new[] { $"{inner}[1].value", $"{inner}[2].value" }));
    }

    /// <summary>
    /// On a page without languages, a block whose type varies by language has one value for a varying property. The
    /// backoffice stores it without a language, exposed without one and in each mandatory language. After Umbraco has sent
    /// it to the backoffice again, it is that of the default language.
    /// </summary>
    /// <param name="culture">The language of the values.</param>
    /// <param name="exposed">The languages the block is exposed in.</param>
    /// <param name="text">The text.</param>
    /// <param name="valid">Whether the page can be published.</param>
    /// <param name="marked">
    /// Whether the validation the backoffice asks for gives a path. It does not know that the page has no languages.
    /// </param>
    /// <returns>A task.</returns>
    [TestCase(null, new string?[] { null }, "", false, false)]
    [TestCase(null, new string?[] { null, English }, "", false, false)]
    [TestCase(English, new string?[] { English }, "", false, true)]
    [TestCase(null, new string?[] { null }, "filled", true, false)]
    [TestCase(null, new string?[] { null, English }, "filled", true, false)]
    [TestCase(English, new string?[] { English }, "filled", true, false)]
    public async Task A_varying_block_is_judged_on_a_page_without_languages(
        string? culture,
        string?[] exposed,
        string text,
        bool valid,
        bool marked)
    {
        ContentType varying = await this.CreateElementTypeAsync("varying", ContentVariation.Culture);
        DataType list = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockList,
            new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = varying.Key });
        ContentType invariantPage = await this.CreatePageTypeAsync("invariantPage", ContentVariation.Nothing, list);
        string value = TestBlock.Value(
            Constants.PropertyEditors.Aliases.BlockList,
            new TestBlock(varying, new("toggle", "1", culture), new("text", text, culture)) { Exposed = exposed });

        IContent page = new Content("Home", Constants.System.Root, this.GetRequiredService<IContentTypeService>().Get(invariantPage.Key)!);
        page.SetValue("blocks", value);
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        PublishResult result = this.ContentService.Publish(page, ["*"]);

        Assert.Multiple(async () =>
        {
            Assert.That(result.Result, Is.EqualTo(valid ? PublishResultType.SuccessPublish : PublishResultType.FailedPublishContentInvalid));
            Assert.That(await this.ValidateAsync(invariantPage, value), Is.EqualTo(marked ? new[] { ".contentData[0].values[1].value" } : []));
        });
    }

    /// <summary>
    /// On a page with languages, the same block type is judged per language.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_varying_block_is_judged_per_language_on_a_page_with_languages()
    {
        ContentType varying = await this.CreateElementTypeAsync("varying", ContentVariation.Culture);
        DataType list = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockList,
            new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = varying.Key });
        ContentType type = await this.CreatePageTypeAsync("varyingPage", ContentVariation.Culture, list);
        string value = TestBlock.Value(
            Constants.PropertyEditors.Aliases.BlockList,
            new TestBlock(
                varying,
                new("toggle", "1", English),
                new("text", "filled", English),
                new("toggle", "1", Danish),
                new("text", string.Empty, Danish))
            {
                Exposed = [English, Danish],
            });

        IContent page = new Content("Home", Constants.System.Root, this.GetRequiredService<IContentTypeService>().Get(type.Key)!);
        page.SetCultureName("Home", English);
        page.SetCultureName("Hjem", Danish);
        page.SetValue("blocks", value);
        Assert.That(this.ContentService.Save(page).Success, Is.True);

        Assert.That(this.ContentService.Publish(page, [Danish]).Result, Is.EqualTo(PublishResultType.FailedPublishContentInvalid));
        page = this.ContentService.GetById(page.Id)!;
        Assert.That(this.ContentService.Publish(page, [English]).Success, Is.True);
        Assert.That(await this.ValidateAsync(type, value), Is.EqualTo(new[] { ".contentData[0].values[3].value" }));
    }

    /// <summary>
    /// A block type that varies by language, inside a block whose type does not vary: the website shows one value, also on a
    /// page with languages. Umbraco itself validates the values of each language in the nested block, and so refuses the Danish
    /// text too, which the website does not show.
    /// </summary>
    /// <param name="culture">The language of the values.</param>
    /// <param name="text">The text.</param>
    /// <param name="valid">Whether the page can be published.</param>
    /// <param name="marked">Whether the validation the backoffice asks for gives a path.</param>
    /// <returns>A task.</returns>
    [TestCase(null, "", false, false)]
    [TestCase(English, "", false, true)]
    [TestCase(Danish, "", false, true)]
    [TestCase(null, "filled", true, false)]
    [TestCase(English, "filled", true, false)]
    public async Task A_varying_block_in_an_invariant_block_is_judged_on_a_page_with_languages(string? culture, string text, bool valid, bool marked)
    {
        (IContent page, ContentType type) = await this.SavePageWithNestedBlockAsync([culture], new("toggle", "1", culture), new("text", text, culture));
        string value = page.GetValue<string>("blocks")!;

        PublishResult result = this.ContentService.Publish(page, [English, Danish]);

        string[] paths = await this.ValidateAsync(type, value);
        Assert.Multiple(() =>
        {
            Assert.That(result.Result, Is.EqualTo(valid ? PublishResultType.SuccessPublishCulture : PublishResultType.FailedPublishContentInvalid));
            Assert.That(paths, Is.EqualTo(marked ? new[] { ".contentData[0].values[0].value.contentData[0].values[1].value" } : []));
        });
    }

    /// <summary>
    /// A draft in English does not refuse the publish of Danish only, which leaves the English values as they are.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task An_empty_text_in_a_language_that_is_not_published_refuses_nothing()
    {
        (IContent page, _) = await this.SavePageWithNestedBlockAsync(
            [English, Danish],
            new("toggle", "1", English),
            new("text", string.Empty, English),
            new("toggle", "1", Danish),
            new("text", "filled", Danish));

        Assert.That(this.ContentService.Publish(page, [Danish]).Result, Is.EqualTo(PublishResultType.SuccessPublishCulture));
        page = this.ContentService.GetById(page.Id)!;
        Assert.That(this.ContentService.Publish(page, [English]).Result, Is.EqualTo(PublishResultType.FailedPublishContentInvalid));
    }

    /// <summary>
    /// Every way to publish refuses a page with an empty text in a block, unless the text is not mandatory or the block is
    /// not exposed.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <param name="text">The text in the block.</param>
    /// <param name="exposed">Whether the block is exposed.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Every_way_to_publish_judges_a_block(
        [Values] PublishPath path,
        [Values("", "filled")] string text,
        [Values] bool exposed)
    {
        ContentType type = await this.CreatePageTypeAsync("invariantPage", ContentVariation.Nothing, this.blockList);
        IContent page = this.SavePage(type, this.Blocks((text, "filled", exposed)));

        (bool published, string[] invalid) = await this.Publisher.PublishAsync(page, path);

        Assert.That(published, Is.EqualTo(text.Length > 0 || !exposed));
        Assert.That(invalid, published || path is PublishPath.Branch ? Is.Empty : Is.EqualTo(new[] { "blocks" }));
    }

    /// <summary>
    /// The same for a text in a block list in a block in an area of a block grid.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <param name="text">The text in the inner block.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Every_way_to_publish_judges_a_nested_block([Values] PublishPath path, [Values("", "filled")] string text)
    {
        ContentType outer = await this.CreateOuterTypeAsync(this.blockList);
        DataType grid = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockGrid,
            new BlockGridConfiguration.BlockGridBlockConfiguration { ContentElementTypeKey = outer.Key, AllowAtRoot = true, AllowInAreas = true });
        ContentType type = await this.CreatePageTypeAsync("gridPage", ContentVariation.Nothing, grid);
        TestBlock inArea = new(outer, new TestBlockValue("nested", this.Blocks((text, "filled", true))));
        IContent page = this.SavePage(
            type,
            TestBlock.Value(Constants.PropertyEditors.Aliases.BlockGrid, new TestBlock(outer) { Area = [inArea] }));

        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.EqualTo(text.Length > 0));
    }

    /// <summary>
    /// What Umbraco does with a text in a block that is always mandatory, on a site with the rule. The rule is stricter: see
    /// <see cref="Every_way_to_publish_judges_a_block"/>.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <param name="varies">Whether the page has languages; the default one is then published.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Umbracos_own_mandatory_in_a_block([Values] PublishPath path, [Values] bool varies)
    {
        ContentType type = varies
            ? this.pageType
            : await this.CreatePageTypeAsync("invariantPage", ContentVariation.Nothing, this.blockList);
        IContent page = this.SavePage(type, this.Blocks(("filled", string.Empty, true)));

        (bool published, _) = await this.Publisher.PublishAsync(page, path, varies ? English : null);

        Assert.That(published, Is.EqualTo(!varies && path is not PublishPath.Backoffice));
    }

    /// <summary>
    /// The validation the backoffice asks for before it publishes a page gives one error for the empty text.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Validating_a_saved_page_gives_the_path_once()
    {
        ContentType type = await this.CreatePageTypeAsync("invariantPage", ContentVariation.Nothing, this.blockList);
        string value = this.Blocks((string.Empty, "filled", true));
        IContent page = this.SavePage(type, value);

        PropertyValidationError error = (await this.ValidateUpdateAsync(page, value)).Single();

        Assert.Multiple(() =>
        {
            Assert.That(error.Alias, Is.EqualTo("blocks"));
            Assert.That(error.JsonPath, Is.EqualTo(".contentData[0].values[1].value"));
            Assert.That(error.ErrorMessages, Is.Not.Empty);
        });
    }

    /// <summary>
    /// The errors of a validation pattern and of the rule on the same text have a path each: two errors with the same
    /// property, language and path would be one too many for Umbraco's answer.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_pattern_and_the_rule_report_no_path_twice()
    {
        IContentTypeService contentTypes = this.GetRequiredService<IContentTypeService>();
        IContentType stored = contentTypes.Get(this.element.Key)!;
        stored.PropertyTypes.Single(property => property.Alias == "text").ValidationRegExp = "^[0-9]+$";
        Assert.That((await contentTypes.UpdateAsync(stored, Constants.Security.SuperUserKey)).Success, Is.True);
        ContentType type = await this.CreatePageTypeAsync("invariantPage", ContentVariation.Nothing, this.blockList);
        string value = this.Blocks(("letters", "filled", true), (string.Empty, "filled", true), (" ", "filled", true), ("1", "filled", true));
        IContent page = this.SavePage(type, value);

        PropertyValidationError[] errors = await this.ValidateUpdateAsync(page, value);

        Assert.That(
            errors.Select(error => (error.Alias, error.Culture, error.JsonPath)),
            Is.EquivalentTo(Enumerable.Range(0, 3).Select(block => ("blocks", (string?)null, $".contentData[{block}].values[1].value"))));
    }

    // A page with languages and a block that varies in a block that does not. Danish is mandatory and English, the default
    // language, is not: then a publish of Danish also judges the values without a language.
    private async Task<(IContent Page, ContentType Type)> SavePageWithNestedBlockAsync(string?[] exposed, params TestBlockValue[] values)
    {
        ILanguageService languages = this.GetRequiredService<ILanguageService>();
        foreach (string code in new[] { English, Danish })
        {
            ILanguage language = (await languages.GetAsync(code))!;
            language.IsMandatory = code == Danish;
            Assert.That((await languages.UpdateAsync(language, Constants.Security.SuperUserKey)).Success, Is.True);
        }

        ContentType varying = await this.CreateElementTypeAsync("varying", ContentVariation.Culture);
        DataType inner = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockList,
            new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = varying.Key });
        ContentType outer = await this.CreateOuterTypeAsync(inner);
        DataType list = await this.CreateDataTypeAsync(
            Constants.PropertyEditors.Aliases.BlockList,
            new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = outer.Key });
        ContentType type = await this.CreatePageTypeAsync("varyingPage", ContentVariation.Culture, list);
        string nested = TestBlock.Value(Constants.PropertyEditors.Aliases.BlockList, new TestBlock(varying, values) { Exposed = exposed });

        IContent page = new Content("Home", Constants.System.Root, this.GetRequiredService<IContentTypeService>().Get(type.Key)!);
        page.SetCultureName("Home", English);
        page.SetCultureName("Hjem", Danish);
        page.SetValue("blocks", TestBlock.Value(Constants.PropertyEditors.Aliases.BlockList, new TestBlock(outer, new TestBlockValue("nested", nested))));
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return (page, type);
    }

    // An element type without languages that holds blocks.
    private async Task<ContentType> CreateOuterTypeAsync(DataType blocks)
    {
        var outer = new ContentType(this.GetRequiredService<IShortStringHelper>(), -1)
        {
            Alias = "outer",
            Name = "outer",
            Icon = "icon-document",
            IsElement = true,
        };
        PropertyType nested = this.Property("nested", Constants.PropertyEditors.Aliases.BlockList, blocks.Key, ValueStorageType.Ntext);
        Assert.That(outer.AddPropertyType(nested, "content", "Content"), Is.True);
        await this.CreateAsync(outer);
        return outer;
    }

    private PropertyType Property(string alias, string editor, Guid dataType, ValueStorageType storage = ValueStorageType.Nvarchar) =>
        new(this.GetRequiredService<IShortStringHelper>(), editor, storage) { Alias = alias, Name = alias, DataTypeKey = dataType };

    // An element type with the toggle, the text and the rule.
    private async Task<ContentType> CreateElementTypeAsync(string alias, ContentVariation variations, params PropertyType[] more)
    {
        var type = new ContentType(this.GetRequiredService<IShortStringHelper>(), -1)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            IsElement = true,
            Variations = variations,
        };
        PropertyType toggle = this.Property(
            "toggle",
            Constants.PropertyEditors.Aliases.Boolean,
            Constants.DataTypes.Guids.CheckboxGuid,
            ValueStorageType.Integer);
        PropertyType text = this.Property("text", Constants.PropertyEditors.Aliases.TextBox, Constants.DataTypes.Guids.TextstringGuid);
        toggle.Variations = variations;
        text.Variations = variations;
        foreach (PropertyType property in more.Prepend(text).Prepend(toggle))
        {
            Assert.That(type.AddPropertyType(property, "content", "Content"), Is.True);
        }

        await this.CreateAsync(type);

        var rules = new DocTypeRuleSet();
        rules.Properties[text.Key] = new PropertyRules
        {
            MandatoryWhen = [new() { Trigger = toggle.Key, Comparison = ConditionComparison.Equals, Value = "true" }],
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
        return type;
    }

    private async Task<DataType> CreateDataTypeAsync(string editor, object block)
    {
        var dataType = new DataType(
            this.GetRequiredService<PropertyEditorCollection>()[editor]!,
            this.GetRequiredService<IConfigurationEditorJsonSerializer>())
        {
            Name = $"{editor} {Guid.NewGuid()}",
            ConfigurationData = new Dictionary<string, object> { ["blocks"] = new[] { block } },
        };
        Assert.That((await this.GetRequiredService<IDataTypeService>().CreateAsync(dataType, Constants.Security.SuperUserKey)).Success, Is.True);
        return dataType;
    }

    private async Task<ContentType> CreatePageTypeAsync(string alias, ContentVariation variations, DataType blocks)
    {
        var type = new ContentType(this.GetRequiredService<IShortStringHelper>(), -1)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            AllowedAsRoot = true,
            Variations = variations,
        };
        Assert.That(
            type.AddPropertyType(this.Property("blocks", blocks.EditorAlias, blocks.Key, ValueStorageType.Ntext), "content", "Content"),
            Is.True);
        await this.CreateAsync(type);
        return type;
    }

    private async Task CreateAsync(ContentType type)
    {
        Attempt<ContentTypeOperationStatus> created =
            await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());
    }

    // The paths of the validation the backoffice asks for.
    private async Task<string[]> ValidateAsync(ContentType type, string blocks)
    {
        var model = new ContentCreateModel
        {
            ContentTypeKey = type.Key,
            ParentKey = Constants.System.RootKey,
            Variants = type.VariesByCulture()
                ? [new VariantModel { Culture = English, Name = "Home" }, new VariantModel { Culture = Danish, Name = "Hjem" }]
                : [new VariantModel { Name = "Home" }],
            Properties = [new PropertyValueModel { Alias = "blocks", Value = blocks }],
        };

        Attempt<ContentValidationResult, ContentEditingOperationStatus> answer =
            await this.GetRequiredService<IContentEditingService>().ValidateCreateAsync(model, Constants.Security.SuperUserKey);

        Assert.That(answer.Status, Is.AnyOf(ContentEditingOperationStatus.Success, ContentEditingOperationStatus.PropertyValidationError));
        return [.. answer.Result.ValidationErrors.Select(error => error.JsonPath)];
    }

    private async Task<PropertyValidationError[]> ValidateUpdateAsync(IContent page, string blocks)
    {
        var model = new ValidateContentUpdateModel
        {
            Variants = [new VariantModel { Name = "Home" }],
            Properties = [new PropertyValueModel { Alias = "blocks", Value = blocks }],
        };

        Attempt<ContentValidationResult, ContentEditingOperationStatus> answer =
            await this.GetRequiredService<IContentEditingService>().ValidateUpdateAsync(page.Key, model, Constants.Security.SuperUserKey);

        Assert.That(answer.Status, Is.EqualTo(ContentEditingOperationStatus.PropertyValidationError));
        return [.. answer.Result.ValidationErrors];
    }

    // The page is named in both languages when its type varies.
    private IContent SavePage(ContentType type, string blocks)
    {
        IContent page = new Content("Home", Constants.System.Root, this.GetRequiredService<IContentTypeService>().Get(type.Key)!);
        if (type.VariesByCulture())
        {
            page.SetCultureName("Home", English);
            page.SetCultureName("Hjem", Danish);
        }

        page.SetValue("blocks", blocks);
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }

    private string Blocks(params (string Text, string Always, bool Exposed)[] blocks) => TestBlock.Value(
        Constants.PropertyEditors.Aliases.BlockList,
        [
            .. blocks.Select(block => new TestBlock(this.element, new("toggle", "1"), new("text", block.Text), new("always", block.Always))
            {
                Exposed = block.Exposed ? [null] : [],
            }),
        ]);
}
