// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests a published page with two languages, neither of them mandatory, and an invariant text that is mandatory while an
/// invariant toggle is on. Umbraco's publish then does not tell which language is the default one.
/// </summary>
[TestFixture]
internal sealed class DefaultLanguagePublishTests : DocTypeRulesTestBase
{
    private const string English = "en-US";
    private const string Danish = "da-DK";

    private IContent page = null!;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    /// <summary>
    /// Publishes the page in both languages with the toggle off, stores the rule, and saves the page with the toggle on
    /// and the text empty.
    /// </summary>
    /// <returns>A task.</returns>
    [SetUp]
    public async Task CreatePageAsync()
    {
        ILanguageService languages = this.GetRequiredService<ILanguageService>();
        ILanguage english = (await languages.GetAsync(English))!;
        Assert.That(english.IsDefault, Is.True);
        english.IsMandatory = false;
        Assert.That((await languages.UpdateAsync(english, Constants.Security.SuperUserKey)).Success, Is.True);
        Assert.That(
            (await languages.CreateAsync(new LanguageBuilder().WithCultureInfo(Danish).Build(), Constants.Security.SuperUserKey)).Success,
            Is.True);

        IShortStringHelper shortStrings = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStrings, -1)
        {
            Alias = "page",
            Name = "page",
            Icon = "icon-document",
            AllowedAsRoot = true,
            Variations = ContentVariation.Culture,
        };
        var toggle = new PropertyType(shortStrings, Constants.PropertyEditors.Aliases.Boolean, ValueStorageType.Integer)
        {
            Alias = "toggle",
            Name = "toggle",
            DataTypeKey = Constants.DataTypes.Guids.CheckboxGuid,
            Variations = ContentVariation.Nothing,
        };
        var text = new PropertyType(shortStrings, Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar)
        {
            Alias = "text",
            Name = "text",
            DataTypeKey = Constants.DataTypes.Guids.TextstringGuid,
            Variations = ContentVariation.Nothing,
        };
        Assert.That(type.AddPropertyType(toggle, "content", "Content"), Is.True);
        Assert.That(type.AddPropertyType(text, "content", "Content"), Is.True);
        IContentTypeService contentTypes = this.GetRequiredService<IContentTypeService>();
        var created = await contentTypes.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());

        this.page = new Content("Home", Constants.System.Root, contentTypes.Get(type.Key)!);
        this.page.SetCultureName("Home", English);
        this.page.SetCultureName("Hjem", Danish);
        Assert.That(this.ContentService.Save(this.page).Success, Is.True);
        Assert.That(this.ContentService.Publish(this.page, [English, Danish]).Success, Is.True);

        var rules = new DocTypeRuleSet();
        rules.Properties[text.Key] = new PropertyRules
        {
            MandatoryWhen = [new() { Trigger = toggle.Key, Comparison = ConditionComparison.Equals, Value = "true" }],
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));

        this.page = this.ContentService.GetById(this.page.Id)!;
        this.page.SetValue("toggle", 1);
        Assert.That(this.ContentService.Save(this.page).Success, Is.True);
    }

    /// <summary>
    /// The invariant values go live with the default language, so the empty text refuses it. With a text it publishes.
    /// </summary>
    [Test]
    public void Publishing_the_default_language_is_refused_while_the_text_is_empty()
    {
        PublishResult refused = this.ContentService.Publish(this.page, [English]);

        Assert.Multiple(() =>
        {
            Assert.That(refused.Result, Is.EqualTo(PublishResultType.FailedPublishContentInvalid));
            Assert.That(refused.InvalidProperties?.Select(p => p.Alias), Is.EqualTo(new[] { "text" }));
        });

        IContent filled = this.ContentService.GetById(this.page.Id)!;
        filled.SetValue("text", "filled");
        Assert.That(this.ContentService.Save(filled).Success, Is.True);
        Assert.That(this.ContentService.Publish(filled, [English]).Success, Is.True);
    }

    /// <summary>
    /// With another language the invariant values do not go live, so they do not stop it.
    /// </summary>
    [Test]
    public void Publishing_only_another_language_is_allowed()
    {
        Assert.That(this.ContentService.Publish(this.page, [Danish]).Success, Is.True);

        Assert.That(this.ContentService.GetById(this.page.Id)!.GetValue("toggle", published: true), Is.Not.EqualTo(1));
    }
}
