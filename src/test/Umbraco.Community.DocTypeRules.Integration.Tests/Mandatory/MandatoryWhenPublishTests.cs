// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Cms.Tests.Common.Builders;
using Umbraco.Cms.Tests.Common.Builders.Extensions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests that a page with an empty conditionally mandatory property is refused in every way to publish it: the text
/// "buttonText" is mandatory while the toggle "showButton" is on.
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenPublishTests : DocTypeRulesTestBase
{
    private const string English = "en-US";
    private const string Danish = "da-DK";

    private bool rulesAreUnreadable;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private PagePublisher Publisher => new(this.ContentService, this.GetRequiredService<IContentPublishingService>());

    /// <summary>
    /// The validation that Umbraco's services get is the one with the rules.
    /// </summary>
    [Test]
    public void The_validation_with_the_rules_is_registered() =>
        Assert.That(this.GetRequiredService<IPropertyValidationService>(), Is.TypeOf<ConditionalMandatoryValidationService>());

    /// <summary>
    /// While the toggle is on, the page is saved without a text, but not published until it has one.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task An_empty_text_is_refused_while_the_toggle_is_on([Values] PublishPath path)
    {
        ContentType type = await this.CreateButtonTypeAsync();
        IContent page = this.SavePage(type, ("showButton", 1));

        (bool published, string[] invalid) = await this.Publisher.PublishAsync(page, path);

        Assert.That(published, Is.False);
        Assert.That(invalid, path is PublishPath.Branch ? Is.Empty : Is.EqualTo(new[] { "buttonText" }));

        page = this.ContentService.GetById(page.Id)!;
        page.SetValue("buttonText", "Read more");
        Assert.That(this.ContentService.Save(page).Success, Is.True);
        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.True);
    }

    /// <summary>
    /// While the toggle is off, the text can stay empty.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task An_empty_text_is_published_while_the_toggle_is_off([Values] PublishPath path)
    {
        ContentType type = await this.CreateButtonTypeAsync();
        IContent page = this.SavePage(type, ("showButton", 0));

        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.True);
    }

    /// <summary>
    /// A toggle and a text per language: only the language with the toggle on is refused.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Only_the_language_with_the_toggle_on_is_refused([Values] PublishPath path)
    {
        Assert.That(
            (await this.GetRequiredService<ILanguageService>()
                .CreateAsync(new LanguageBuilder().WithCultureInfo(Danish).Build(), Constants.Security.SuperUserKey)).Success,
            Is.True);
        ContentType type = await this.CreateButtonTypeAsync(ContentVariation.Culture);
        var page = new Content("Home", Constants.System.Root, type);
        page.SetCultureName("Home", English);
        page.SetCultureName("Hjem", Danish);
        page.SetValue("showButton", 0, English);
        page.SetValue("showButton", 1, Danish);
        Assert.That(this.ContentService.Save(page).Success, Is.True);

        Assert.That((await this.Publisher.PublishAsync(page, path, English)).Published, Is.True);
        Assert.That((await this.Publisher.PublishAsync(page, path, Danish)).Published, Is.False);
    }

    /// <summary>
    /// A text that its own "show only when" hides is not mandatory.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <param name="shown">Whether the condition that shows the text holds.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task An_empty_text_is_refused_only_while_it_is_shown([Values] PublishPath path, [Values] bool shown)
    {
        ContentType type = await this.CreateButtonTypeAsync(withShowWhen: true);
        IContent page = this.SavePage(type, ("showButton", 1), ("showText", shown ? 1 : 0));

        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.EqualTo(!shown));
    }

    /// <summary>
    /// On a type without rules, on a site with a rule on another type, Umbraco's own mandatory does what it did.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <param name="text">The text of the mandatory property.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_type_without_rules_keeps_the_mandatory_of_Umbraco([Values] PublishPath path, [Values("", "filled")] string text)
    {
        await this.CreateButtonTypeAsync();
        PropertyType mandatory = this.Text("title");
        mandatory.Mandatory = true;
        ContentType plain = await this.CreateTypeAsync("plain", ContentVariation.Nothing, this.Toggle("showButton"), this.Text("buttonText"), mandatory);
        IContent page = this.SavePage(plain, ("showButton", 1), ("title", text));

        (bool published, string[] invalid) = await this.Publisher.PublishAsync(page, path);

        Assert.That(published, Is.EqualTo(text.Length > 0));
        Assert.That(invalid, published || path is PublishPath.Branch ? Is.Empty : Is.EqualTo(new[] { "title" }));
    }

    /// <summary>
    /// Rules that cannot be read stop nobody from publishing. Those that were read before are still enforced, until something
    /// changes.
    /// </summary>
    /// <param name="path">The way to publish.</param>
    /// <param name="knownToHaveRules">Whether the site was read before, and so is known to have such a rule.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Rules_that_cannot_be_read_refuse_nothing([Values] PublishPath path, [Values] bool knownToHaveRules)
    {
        ContentType type = await this.CreateButtonTypeAsync();
        IContent page = this.SavePage(type, ("showButton", 1));
        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.False);
        this.rulesAreUnreadable = true;
        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.False);

        if (knownToHaveRules)
        {
            this.GetRequiredService<ContentTypeChanges>().Count();
        }
        else
        {
            this.GetRequiredService<DocTypeRulesCache>().Clear(type.Key);
        }

        Assert.That((await this.Publisher.PublishAsync(page, path)).Published, Is.True);
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);

        // NUnit uses one instance for all tests of the class.
        this.rulesAreUnreadable = false;
        builder.Services.AddUnique<IDocTypeRulesStore>(provider => this.FailingOnDemand(provider.CreateInstance<DocTypeRulesStore>()));
    }

    private IDocTypeRulesStore FailingOnDemand(IDocTypeRulesStore real)
    {
        var store = new Mock<IDocTypeRulesStore>(MockBehavior.Strict);
        store
            .Setup(s => s.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Returns((Guid key, CancellationToken ct) => this.Readable(real).GetAsync(key, ct));
        store
            .Setup(s => s.GetManyAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .Returns((IReadOnlyCollection<Guid> keys, CancellationToken ct) => this.Readable(real).GetManyAsync(keys, ct));
        store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns((CancellationToken ct) => this.Readable(real).GetAllAsync(ct));
        store
            .Setup(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<DocTypeRuleSet>(), It.IsAny<CancellationToken>()))
            .Returns((Guid key, DocTypeRuleSet rules, CancellationToken ct) => real.SaveAsync(key, rules, ct));
        return store.Object;
    }

    private IDocTypeRulesStore Readable(IDocTypeRulesStore real) =>
        this.rulesAreUnreadable ? throw new InvalidOperationException("The rules cannot be read.") : real;

    private Task<ContentType> CreateButtonTypeAsync(bool withShowWhen) => this.CreateButtonTypeAsync(ContentVariation.Nothing, withShowWhen);

    private async Task<ContentType> CreateButtonTypeAsync(ContentVariation variations = ContentVariation.Nothing, bool withShowWhen = false)
    {
        PropertyType showButton = this.Toggle("showButton");
        PropertyType showText = this.Toggle("showText");
        PropertyType buttonText = this.Text("buttonText");
        ContentType type = await this.CreateTypeAsync("button", variations, showButton, showText, buttonText);

        var rules = new DocTypeRuleSet();
        rules.Properties[buttonText.Key] = new PropertyRules
        {
            MandatoryWhen = [new() { Trigger = showButton.Key, Comparison = ConditionComparison.Equals, Value = "true" }],
            ShowWhen = withShowWhen ? [new() { Trigger = showText.Key, Comparison = ConditionComparison.Equals, Value = "true" }] : null,
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
        return type;
    }

    private PropertyType Toggle(string alias) =>
        new(this.GetRequiredService<IShortStringHelper>(), Constants.PropertyEditors.Aliases.Boolean, ValueStorageType.Integer)
        {
            Alias = alias,
            Name = alias,
            DataTypeKey = Constants.DataTypes.Guids.CheckboxGuid,
        };

    private PropertyType Text(string alias) =>
        new(this.GetRequiredService<IShortStringHelper>(), Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar)
        {
            Alias = alias,
            Name = alias,
            DataTypeKey = Constants.DataTypes.Guids.TextstringGuid,
        };

    private async Task<ContentType> CreateTypeAsync(string alias, ContentVariation variations, params PropertyType[] properties)
    {
        var type = new ContentType(this.GetRequiredService<IShortStringHelper>(), -1)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            AllowedAsRoot = true,
            Variations = variations,
        };
        foreach (PropertyType property in properties)
        {
            property.Variations = variations;
            Assert.That(type.AddPropertyType(property, "content", "Content"), Is.True);
        }

        var created = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());
        return type;
    }

    private IContent SavePage(ContentType type, params (string Alias, object Value)[] values)
    {
        var page = new Content("Home", Constants.System.Root, type);
        foreach ((string alias, object value) in values)
        {
            page.SetValue(alias, value);
        }

        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page;
    }
}
