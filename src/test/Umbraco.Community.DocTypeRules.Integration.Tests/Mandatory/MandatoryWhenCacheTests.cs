// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.ContentPublishing;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Services.OperationStatus;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests that what is kept of the rules between validations is never out of date and never that of one user. Each test
/// validates a page, so that its rules are kept, makes a change and validates it again. The page has a text "text" that is
/// mandatory while the text "trigger" is "yes".
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenCacheTests : DocTypeRulesTestBase
{
    private const string English = "en-US";

    private DataType triggerType = null!;
    private Guid trigger;
    private Guid text;

    private IContentService ContentService => this.GetRequiredService<IContentService>();

    private IContentTypeService ContentTypes => this.GetRequiredService<IContentTypeService>();

    /// <summary>
    /// A rule that is removed, and one that is stored, count at the next validation.
    /// </summary>
    /// <param name="onComposition">Whether the properties and the rule are on a composition of the type.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_changed_rule_counts([Values] bool onComposition)
    {
        (IContentType type, IContentType owner) = await this.CreateTypesAsync(onComposition);
        int page = this.SavePage(type);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));

        await this.SaveRuleAsync(owner, value: "no");
        Assert.That(this.Invalid(page), Is.Empty);

        await this.SaveRuleAsync(owner);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));
    }

    /// <summary>
    /// A trigger with a new alias is read by that alias.
    /// </summary>
    /// <param name="onComposition">Whether the properties and the rule are on a composition of the type.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_renamed_trigger_counts([Values] bool onComposition)
    {
        (IContentType type, IContentType owner) = await this.CreateTypesAsync(onComposition);
        int page = this.SavePage(type);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));

        await this.UpdateAsync(owner.Key, stored => Property(stored, "trigger").Alias = "renamed");

        Assert.That(this.ContentService.GetById(page)!.GetValue<string>("renamed"), Is.EqualTo("yes"));
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));
    }

    /// <summary>
    /// The rule does nothing while the text is always mandatory, and counts again when it no longer is.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Switching_mandatory_on_and_off_counts()
    {
        (IContentType type, _) = await this.CreateTypesAsync();
        int page = this.SavePage(type);
        int other = this.SavePage(type, "no");
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));
        Assert.That(this.Invalid(other), Is.Empty);

        await this.UpdateAsync(type.Key, stored => Property(stored, "text").Mandatory = true);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));
        Assert.That(this.Invalid(other), Is.EqualTo(new[] { "text" }));

        await this.UpdateAsync(type.Key, stored => Property(stored, "text").Mandatory = false);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));
        Assert.That(this.Invalid(other), Is.Empty);
    }

    /// <summary>
    /// Properties that start to vary by language are judged per language.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_changed_variation_counts()
    {
        (IContentType type, _) = await this.CreateTypesAsync();
        int page = this.SavePage(type);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));

        await this.UpdateAsync(type.Key, stored =>
        {
            stored.Variations = ContentVariation.Culture;
            Property(stored, "trigger").Variations = ContentVariation.Culture;
            Property(stored, "text").Variations = ContentVariation.Culture;
        });

        Assert.That(this.ContentService.GetById(page)!.GetValue<string>("trigger", English), Is.EqualTo("yes"));
        Assert.That(this.Invalid(page, English), Is.EqualTo(new[] { "text" }));
    }

    /// <summary>
    /// A rule whose trigger is deleted no longer counts. It asks for an empty trigger, which a missing one would be too.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_deleted_trigger_counts()
    {
        (IContentType type, IContentType owner) = await this.CreateTypesAsync();
        await this.SaveRuleAsync(owner, ConditionComparison.IsEmpty, null);
        int page = this.SavePage(type, string.Empty);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));

        await this.UpdateAsync(type.Key, stored =>
        {
            stored.RemovePropertyType("trigger");
            PropertyGroup group = stored.PropertyGroups.Single();
            group.PropertyTypes = new PropertyTypeCollection(true, group.PropertyTypes!.Where(property => property.Alias != "trigger"));
        });

        Assert.That(this.ContentTypes.Get(type.Key)!.PropertyTypes.Select(property => property.Alias), Is.EqualTo(new[] { "text" }));
        Assert.That(this.Invalid(page), Is.Empty);
    }

    /// <summary>
    /// A rule on a composition counts for a type from the moment that it uses the composition.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task An_added_composition_counts()
    {
        (_, IContentType composition) = await this.CreateTypesAsync(onComposition: true);
        IContentType later = await this.CreateTypeAsync("later");
        Assert.That(this.Invalid(this.SavePage(later, null)), Is.Empty);

        await this.UpdateAsync(later.Key, stored => Assert.That(stored.AddContentType(this.ContentTypes.Get(composition.Key)!), Is.True));

        Assert.That(this.Invalid(this.SavePage(this.ContentTypes.Get(later.Key)!)), Is.EqualTo(new[] { "text" }));
    }

    /// <summary>
    /// Another property editor on the data type of the trigger, with which the comparison cannot be used, switches the rule
    /// off. The document type itself is not saved then.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_changed_data_type_counts()
    {
        (IContentType type, _) = await this.CreateTypesAsync();
        int page = this.SavePage(type);
        Assert.That(this.Invalid(page), Is.EqualTo(new[] { "text" }));

        IDataTypeService dataTypes = this.GetRequiredService<IDataTypeService>();
        IDataType stored = (await dataTypes.GetAsync(this.triggerType.Key))!;
        stored.Editor = this.GetRequiredService<PropertyEditorCollection>()[Constants.PropertyEditors.Aliases.Tags]!;
        var updated = await dataTypes.UpdateAsync(stored, Constants.Security.SuperUserKey);
        Assert.That(updated.Success, Is.True, updated.Status.ToString());

        // Umbraco 17.0 keeps the document types with the old editor for a few minutes; later versions do not.
        this.GetRequiredService<AppCaches>().RuntimeCache.Clear();
        this.GetRequiredService<AppCaches>().IsolatedCaches.ClearAllCaches();
        Assert.That(
            Property(this.ContentTypes.Get(type.Key)!, "trigger").PropertyEditorAlias,
            Is.EqualTo(Constants.PropertyEditors.Aliases.Tags));
        Assert.That(this.Invalid(page), Is.Empty);
    }

    /// <summary>
    /// Two users in different groups are refused alike, whoever publishes first, and each keeps the effective rules of their
    /// own group: what is kept for the check holds nothing of a user.
    /// </summary>
    /// <param name="limitedFirst">Whether the user in the group with the rules comes first.</param>
    /// <returns>A task.</returns>
    [Test]
    public async Task Users_in_different_groups_get_the_same_answer([Values] bool limitedFirst)
    {
        (IContentType type, _) = await this.CreateTypesAsync();
        await this.SaveRuleAsync(type, forGroup: "limited");
        (string Group, Guid User)[] users = [("limited", await this.CreateUserAsync("limited")), ("other", await this.CreateUserAsync("other"))];
        IContent page = this.ContentService.GetById(this.SavePage(type))!;

        foreach ((string group, Guid user) in (limitedFirst ? users : users.Reverse()).Concat(users))
        {
            EffectivePropertyRules rules = await RulesAsync(group);
            Attempt<ContentPublishingResult, ContentPublishingOperationStatus> answer = await this.GetRequiredService<IContentPublishingService>()
                .PublishAsync(page.Key, [new CulturePublishScheduleModel { Culture = null }], user);

            Assert.That(answer.Status, Is.EqualTo(ContentPublishingOperationStatus.ContentInvalid), group);
            Assert.That(answer.Result.InvalidPropertyAliases, Is.EqualTo(new[] { "text" }), group);
            Assert.That(rules.ReadOnly, Is.EqualTo(group == "limited"), group);
            Assert.That((await RulesAsync(group)).ReadOnly, Is.EqualTo(group == "limited"), group);
        }

        async Task<EffectivePropertyRules> RulesAsync(string group) =>
            (await this.GetRequiredService<IDocTypeRulesService>().GetEffectiveAsync([type.Key], [group], CancellationToken.None))
                .Single().Properties[this.text];
    }

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        DocTypeRulesTestSetup.UseRepositoryCaching(builder);
    }

    private static IPropertyType Property(IContentType type, string alias) => type.PropertyTypes.Single(property => property.Alias == alias);

    private string[] Invalid(int page, string? culture = null)
    {
        CultureImpact impact = culture is null
            ? this.GetRequiredService<ICultureImpactFactory>().ImpactInvariant()
            : this.GetRequiredService<ICultureImpactFactory>().ImpactExplicit(culture, true);
        this.GetRequiredService<IPropertyValidationService>()
            .IsPropertyDataValid(this.ContentService.GetById(page)!, out IProperty[] invalid, impact);
        return [.. invalid.Select(property => property.Alias)];
    }

    private int SavePage(IContentType type, string? triggerValue = "yes")
    {
        var page = new Content("Home", Constants.System.Root, this.ContentTypes.Get(type.Key)!);
        if (triggerValue is not null)
        {
            page.SetValue("trigger", triggerValue);
        }

        Assert.That(this.ContentService.Save(page).Success, Is.True);
        return page.Id;
    }

    private async Task UpdateAsync(Guid key, Action<IContentType> change)
    {
        IContentType stored = this.ContentTypes.Get(key)!;
        change(stored);
        Attempt<ContentTypeOperationStatus> updated = await this.ContentTypes.UpdateAsync(stored, Constants.Security.SuperUserKey);
        Assert.That(updated.Success, Is.True, updated.Result.ToString());
    }

    private async Task SaveRuleAsync(
        IContentType type,
        ConditionComparison comparison = ConditionComparison.Equals,
        string? value = "yes",
        string? forGroup = null)
    {
        var rules = new DocTypeRuleSet();
        rules.Properties[this.text] = new PropertyRules
        {
            MandatoryWhen = [new() { Trigger = this.trigger, Comparison = comparison, Value = value }],
            ReadOnlyForGroups = forGroup is null ? null : [forGroup],
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
    }

    // The type of the page and the type that has the properties and the rule.
    private async Task<(IContentType Type, IContentType Owner)> CreateTypesAsync(bool onComposition = false)
    {
        this.triggerType = new DataType(
            this.GetRequiredService<PropertyEditorCollection>()[Constants.PropertyEditors.Aliases.TextBox]!,
            this.GetRequiredService<IConfigurationEditorJsonSerializer>())
        {
            Name = "trigger",
            DatabaseType = ValueStorageType.Nvarchar,
        };
        Assert.That(
            (await this.GetRequiredService<IDataTypeService>().CreateAsync(this.triggerType, Constants.Security.SuperUserKey)).Success,
            Is.True);

        IContentType owner = await this.CreateTypeAsync("owner", null, ("trigger", this.triggerType.Key), ("text", Constants.DataTypes.Guids.TextstringGuid));
        this.trigger = Property(owner, "trigger").Key;
        this.text = Property(owner, "text").Key;
        IContentType type = onComposition ? await this.CreateTypeAsync("page", owner) : owner;
        await this.SaveRuleAsync(owner);
        return (type, owner);
    }

    private async Task<IContentType> CreateTypeAsync(string alias, IContentType? composition = null, params (string Alias, Guid DataType)[] properties)
    {
        var shortStringHelper = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStringHelper, -1) { Alias = alias, Name = alias, Icon = "icon-document", AllowedAsRoot = true };
        if (composition is not null)
        {
            Assert.That(type.AddContentType(composition), Is.True);
        }

        foreach ((string property, Guid dataType) in properties)
        {
            var propertyType = new PropertyType(shortStringHelper, Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar)
            {
                Alias = property,
                Name = property,
                DataTypeKey = dataType,
            };
            Assert.That(type.AddPropertyType(propertyType, "content", "Content"), Is.True);
        }

        Attempt<ContentTypeOperationStatus> created = await this.ContentTypes.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());
        return this.ContentTypes.Get(type.Key)!;
    }

    private async Task<Guid> CreateUserAsync(string alias)
    {
        var group = new UserGroup(this.GetRequiredService<IShortStringHelper>())
        {
            Name = alias,
            Alias = alias,
            Icon = "icon-users",
            HasAccessToAllLanguages = true,
            StartContentId = Constants.System.Root,
        };
        group.AddAllowedSection(Constants.Applications.Content);
        var createdGroup = await this.GetRequiredService<IUserGroupService>().CreateAsync(group, Constants.Security.SuperUserKey);
        Assert.That(createdGroup.Success, Is.True, createdGroup.Status.ToString());

        string email = $"{alias}@example.com";
        var created = await this.GetRequiredService<IUserService>().CreateAsync(
            Constants.Security.SuperUserKey,
            new UserCreateModel { Email = email, Name = alias, UserName = email, UserGroupKeys = new HashSet<Guid> { createdGroup.Result.Key } },
            true);
        Assert.That(created.Success, Is.True, created.Status.ToString());
        return created.Result.CreatedUser!.Key;
    }
}
