// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Rules;

/// <summary>
/// Tests that the rules follow changes of document types, on a booted Umbraco with the services of the container.
/// </summary>
[TestFixture]
internal sealed class ContentTypeNotificationTests : DocTypeRulesTestBase
{
    private IContentTypeService ContentTypeService => this.GetRequiredService<IContentTypeService>();

    private IDocTypeRulesService Service => this.GetRequiredService<IDocTypeRulesService>();

    /// <summary>
    /// Deleting a document type removes its rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_document_type_removes_its_rules()
    {
        IContentType type = await this.CreateTypeAsync("page");
        IContentType other = await this.CreateTypeAsync("other");
        await this.SaveRulesAsync(type);
        await this.SaveRulesAsync(other);

        await this.ContentTypeService.DeleteAsync(type.Key, Constants.Security.SuperUserKey);

        Assert.Multiple(async () =>
        {
            Assert.That(await this.RecordAsync(type.Key), Is.Null);
            Assert.That(await this.RecordAsync(other.Key), Is.Not.Null);
        });
    }

    /// <summary>
    /// Deleting a parent document type deletes its child types, and their rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_parent_document_type_removes_the_rules_of_its_child_types()
    {
        IContentType parent = await this.CreateTypeAsync("parent");
        IContentType child = await this.CreateTypeAsync("child", parent);
        await this.SaveRulesAsync(child);

        await this.ContentTypeService.DeleteAsync(parent.Key, Constants.Security.SuperUserKey);

        Assert.That(await this.RecordAsync(child.Key), Is.Null);
    }

    /// <summary>
    /// Removing a property removes its rules and keeps the others.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Removing_a_property_removes_its_rules()
    {
        IContentType type = await this.CreateTypeAsync("page");
        Guid kept = Key(type, "pageFirst");
        Guid removed = Key(type, "pageSecond");
        await this.SaveRulesAsync(type);

        type.RemovePropertyType("pageSecond");
        await this.UpdateAsync(type);

        DocTypeRuleSet rules = await this.RulesAsync(type.Key);
        Assert.Multiple(() =>
        {
            Assert.That(rules.Properties.Keys, Is.EquivalentTo(new[] { kept }));
            Assert.That(rules.Properties.Keys, Does.Not.Contain(removed));
            Assert.That(rules.Document.IsEmpty, Is.False);
            Assert.That(rules.Containers, Has.Count.EqualTo(2));
        });
    }

    /// <summary>
    /// Removing a group removes its rules and keeps the others.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Removing_a_group_removes_its_rules()
    {
        IContentType type = await this.CreateTypeAsync("page");
        Guid kept = type.PropertyGroups.Single(g => g.Alias == "main").Key;
        await this.SaveRulesAsync(type);

        type.RemovePropertyGroup("extra");
        await this.UpdateAsync(type);

        DocTypeRuleSet rules = await this.RulesAsync(type.Key);
        Assert.Multiple(() =>
        {
            Assert.That(rules.Containers.Keys, Is.EquivalentTo(new[] { kept }));
            Assert.That(rules.Properties, Has.Count.EqualTo(2), "The properties of a removed group stay on the type.");
        });
    }

    /// <summary>
    /// An element type keeps its property rules and loses its document rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Switching_to_an_element_type_empties_the_document_rules()
    {
        IContentType type = await this.CreateTypeAsync("page");
        await this.SaveRulesAsync(type);

        type.IsElement = true;
        await this.UpdateAsync(type);

        DocTypeRuleSet rules = await this.RulesAsync(type.Key);
        Assert.Multiple(() =>
        {
            Assert.That(rules.Document.IsEmpty, Is.True);
            Assert.That(rules.Properties, Has.Count.EqualTo(2));
            Assert.That(rules.Containers, Has.Count.EqualTo(2));
        });
    }

    /// <summary>
    /// A save of a document type that leaves the rules as they are does not write them.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_save_that_changes_nothing_relevant_does_not_write()
    {
        IContentType type = await this.CreateTypeAsync("page");
        await this.SaveRulesAsync(type);
        DocTypeRulesRecord before = (await this.RecordAsync(type.Key))!;

        type.Description = "Changed";
        await this.UpdateAsync(type);

        Assert.That((await this.RecordAsync(type.Key))!.Updated, Is.EqualTo(before.Updated));
    }

    /// <summary>
    /// The effective rules hold the property rules of a composition of a composition.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Effective_rules_include_nested_compositions()
    {
        IContentType nested = await this.CreateTypeAsync("nested");
        IContentType composition = await this.CreateTypeAsync("composition", nested);
        IContentType type = await this.CreateTypeAsync("page", composition);
        await this.SaveRulesAsync(nested);

        IReadOnlyList<EffectiveRules> result = await this.Service.GetEffectiveAsync([type.Key], [], CancellationToken.None);

        Assert.That(result.Single().Properties.Keys, Is.EquivalentTo(new[] { Key(nested, "nestedFirst"), Key(nested, "nestedSecond") }));
    }

    /// <summary>
    /// Deleting a boundary type removes its key from the restrictions of other types, keeps their other rules, and the
    /// restrictions that count follow.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_a_boundary_type_removes_its_key_from_restrictions()
    {
        IContentType boundary = await this.CreateTypeAsync("boundary");
        IContentType kept = await this.CreateTypeAsync("kept");
        IContentType type = await this.CreateTypeAsync("page");
        await this.SaveRestrictionAsync(type, new() { PreventDelete = true }, boundary, kept);
        Assert.That((await this.RestrictionsAsync())[type.Key].BoundaryTypes, Has.Count.EqualTo(2));

        await this.ContentTypeService.DeleteAsync(boundary.Key, Constants.Security.SuperUserKey);

        CreationRestriction counted = (await this.RestrictionsAsync())[type.Key];
        DocTypeRuleSet rules = await this.RulesAsync(type.Key);
        Assert.Multiple(() =>
        {
            Assert.That(counted.BoundaryTypes, Is.EqualTo(new[] { kept.Key }));
            Assert.That(rules.Document.Creation!.Mode, Is.EqualTo(CreationMode.OnceUnderAncestor));
            Assert.That(rules.Document.Creation.BoundaryTypes, Is.EqualTo(new[] { kept.Key }));
            Assert.That(rules.Document.PreventDelete, Is.True);
        });
    }

    /// <summary>
    /// Deleting the last boundary type removes the restriction and keeps the other rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_the_last_boundary_type_removes_the_restriction()
    {
        IContentType boundary = await this.CreateTypeAsync("boundary");
        IContentType type = await this.CreateTypeAsync("page");
        await this.SaveRestrictionAsync(type, new() { PreventDelete = true }, boundary);
        Assert.That(await this.RestrictionsAsync(), Does.ContainKey(type.Key));

        await this.ContentTypeService.DeleteAsync(boundary.Key, Constants.Security.SuperUserKey);

        DocTypeRuleSet rules = await this.RulesAsync(type.Key);
        Assert.That(await this.RestrictionsAsync(), Does.Not.ContainKey(type.Key));
        Assert.Multiple(() =>
        {
            Assert.That(rules.Document.Creation, Is.Null);
            Assert.That(rules.Document.PreventDelete, Is.True);
        });
    }

    /// <summary>
    /// A rule set that held only the removed restriction is deleted.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Deleting_the_last_boundary_type_deletes_an_empty_rule_set()
    {
        IContentType boundary = await this.CreateTypeAsync("boundary");
        IContentType type = await this.CreateTypeAsync("page");
        await this.SaveRestrictionAsync(type, new(), boundary);
        Assert.That(await this.RecordAsync(type.Key), Is.Not.Null);

        await this.ContentTypeService.DeleteAsync(boundary.Key, Constants.Security.SuperUserKey);

        Assert.That(await this.RecordAsync(type.Key), Is.Null);
    }

    /// <summary>
    /// Deleting the property a condition looks at removes the condition, and keeps the other rules of the property.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Removing_a_trigger_removes_the_condition_that_looks_at_it()
    {
        IContentType type = await this.CreateTypeAsync("page");
        await this.SaveConditionAsync(type, Key(type, "pageFirst"), Key(type, "pageSecond"));

        await this.DeleteSecondPropertyAsync(type);

        PropertyRules rules = (await this.RulesAsync(type.Key)).Properties[Key(type, "pageFirst")];
        Assert.Multiple(() =>
        {
            Assert.That(rules.ShowWhen, Is.Null);
            Assert.That(rules.Extra, Does.ContainKey("marker"));
        });
    }

    /// <summary>
    /// The same for the condition that makes a property mandatory.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Removing_a_trigger_removes_the_mandatory_condition_that_looks_at_it()
    {
        IContentType type = await this.CreateTypeAsync("page");
        Guid property = Key(type, "pageFirst");
        var stored = new PropertyRules
        {
            Extra = Marker(),
            MandatoryWhen = [new RuleCondition { Trigger = Key(type, "pageSecond"), Comparison = ConditionComparison.IsNotEmpty }],
        };
        SaveRulesResult result = await this.Service.SaveAsync(
            type.Key,
            new DocTypeRuleSet { Properties = new() { [property] = stored } },
            CancellationToken.None);
        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
        Assert.That((await this.RulesAsync(type.Key)).Properties[property].MandatoryWhen, Has.Count.EqualTo(1));

        await this.DeleteSecondPropertyAsync(type);

        PropertyRules rules = (await this.RulesAsync(type.Key)).Properties[property];
        Assert.Multiple(() =>
        {
            Assert.That(rules.MandatoryWhen, Is.Null);
            Assert.That(rules.Extra, Does.ContainKey("marker"));
        });
    }

    /// <summary>
    /// Deleting a trigger from a composition removes the condition on a type that uses the composition.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Removing_a_trigger_from_a_composition_removes_the_condition_of_a_type_that_uses_it()
    {
        IContentType composition = await this.CreateTypeAsync("composition");
        IContentType type = await this.CreateTypeAsync("page", composition);
        Guid property = Key(type, "pageFirst");
        await this.SaveConditionAsync(type, property, Key(composition, "compositionSecond"));

        await this.DeleteSecondPropertyAsync(composition);

        PropertyRules rules = (await this.RulesAsync(type.Key)).Properties[property];
        Assert.Multiple(() =>
        {
            Assert.That(rules.ShowWhen, Is.Null);
            Assert.That(rules.Extra, Does.ContainKey("marker"));
        });
    }

    private static Guid Key(IContentType type, string alias) => type.PropertyTypes.Single(p => p.Alias == alias).Key;

    private static Dictionary<string, JsonElement> Marker() => new() { ["marker"] = JsonSerializer.SerializeToElement(true) };

    private async Task<IContentType> CreateTypeAsync(string alias, IContentType? parent = null)
    {
        var shortStringHelper = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStringHelper, -1) { Alias = alias, Name = alias, Icon = "icon-document" };
        if (parent is not null)
        {
            type.SetParent(parent);
            Assert.That(type.AddContentType(parent), Is.True);
        }

        foreach ((string group, string property) in new[] { ("main", alias + "First"), ("extra", alias + "Second") })
        {
            // Groups are unique per composed type, so only the first type of a chain gets the plain names.
            string groupAlias = parent is null ? group : alias + group;
            Assert.That(type.AddPropertyGroup(groupAlias, groupAlias), Is.True);
            var propertyType = new PropertyType(shortStringHelper, Constants.PropertyEditors.Aliases.TextBox, ValueStorageType.Nvarchar)
            {
                Alias = property,
                Name = property,
                DataTypeId = Constants.DataTypes.Textbox,
            };
            Assert.That(type.AddPropertyType(propertyType, groupAlias), Is.True);
        }

        var result = await this.ContentTypeService.CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
        return this.ContentTypeService.Get(type.Key)!;
    }

    private async Task UpdateAsync(IContentType type)
    {
        var result = await this.ContentTypeService.UpdateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(result.Success, Is.True, result.Result.ToString());
    }

    // Removing a property from a fetched type does not mark its group as changed, and Umbraco then keeps the property in
    // the database. Setting the group's properties does, so the deletion is stored as one from the editor is.
    private async Task DeleteSecondPropertyAsync(IContentType type)
    {
        type.PropertyGroups.Single(g => g.PropertyTypes!.Any(p => p.Alias == type.Alias + "Second")).PropertyTypes =
            new PropertyTypeCollection(true);
        await this.UpdateAsync(type);
        Assert.That(
            this.ContentTypeService.Get(type.Key)!.PropertyTypes.Select(p => p.Alias),
            Is.EqualTo(new[] { type.Alias + "First" }));
    }

    private async Task SaveRulesAsync(IContentType type)
    {
        var rules = new DocTypeRuleSet
        {
            Document = new() { Extra = Marker() },
            Properties = type.PropertyTypes.ToDictionary(p => p.Key, _ => new PropertyRules { Extra = Marker() }),
            Containers = type.PropertyGroups.ToDictionary(g => g.Key, _ => new ContainerRules { Extra = Marker() }),
        };

        SaveRulesResult result = await this.Service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
        Assert.That(await this.RecordAsync(type.Key), Is.Not.Null);
    }

    private async Task SaveConditionAsync(IContentType type, Guid property, Guid trigger)
    {
        var rules = new DocTypeRuleSet
        {
            Properties = new()
            {
                [property] = new PropertyRules
                {
                    Extra = Marker(),
                    ShowWhen = [new RuleCondition { Trigger = trigger, Comparison = ConditionComparison.IsNotEmpty }],
                },
            },
        };

        SaveRulesResult result = await this.Service.SaveAsync(type.Key, rules, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
        Assert.That((await this.RulesAsync(type.Key)).Properties[property].ShowWhen, Has.Count.EqualTo(1));
    }

    private Task<IReadOnlyDictionary<Guid, CreationRestriction>> RestrictionsAsync() =>
        this.GetRequiredService<ICreationRestrictionsProvider>().GetAsync(CancellationToken.None);

    private async Task SaveRestrictionAsync(IContentType type, DocumentRules document, params IContentType[] boundaryTypes)
    {
        document.Creation = new() { Mode = CreationMode.OnceUnderAncestor, BoundaryTypes = [.. boundaryTypes.Select(t => t.Key)] };

        SaveRulesResult result = await this.Service.SaveAsync(type.Key, new() { Document = document }, CancellationToken.None);

        Assert.That(result.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', result.Errors));
    }

    private async Task<DocTypeRuleSet> RulesAsync(Guid key) =>
        (await this.Service.GetAsync(key, CancellationToken.None))!.Value.Rules;

    private async Task<DocTypeRulesRecord?> RecordAsync(Guid key)
    {
        await using DocTypeRulesDbContext dbContext =
            await this.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync();
        return await dbContext.Records.AsNoTracking().SingleOrDefaultAsync(r => r.DocumentTypeKey == key);
    }
}
