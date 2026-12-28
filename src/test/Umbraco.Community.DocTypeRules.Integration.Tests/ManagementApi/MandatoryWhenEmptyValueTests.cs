// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Community.DocTypeRules.BackOffice.Controllers;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.ManagementApi;

/// <summary>
/// Pins what the server calls empty, per property editor: Umbraco's own check of the value that it stores for what the
/// backoffice sends. The browser has its own answer, <c>isEmptyValue</c> in <c>src/conditions/mandatory.ts</c>.
/// </summary>
[TestFixture]
internal sealed class MandatoryWhenEmptyValueTests : RulesApiTestBase<GetRulesController>
{
    private const string NoBlocks = """{"layout":{},"contentData":[],"settingsData":[],"expose":[]}""";
    private const string NoBlocksInLayout = """{"layout":{"Umbraco.BlockList":[]},"contentData":[],"settingsData":[],"expose":[]}""";

    // The alias of the property editor, the value as the backoffice sends it as JSON (null when it sends none; KEY is the
    // key of an element type and of a media item), and whether a publish is refused.
    private static readonly object?[][] Cases =
    [
        ["Umbraco.TextBox", null, true],
        ["Umbraco.TextBox", "\"\"", true],
        ["Umbraco.TextBox", "\" \"", true],
        ["Umbraco.TextBox", "\"a\"", false],
        ["Umbraco.TextArea", null, true],
        ["Umbraco.TextArea", "\"\"", true],
        ["Umbraco.TextArea", "\"\\n\"", true],
        ["Umbraco.TextArea", "\"a\"", false],
        ["Umbraco.TextArea", "\"[]\"", false],
        ["Umbraco.RichText", null, true],
        ["Umbraco.RichText", """{"markup":"","blocks":""" + NoBlocks + "}", true],
        ["Umbraco.RichText", """{"markup":"<p></p>","blocks":""" + NoBlocks + "}", false],
        ["Umbraco.RichText", """{"markup":"<p>a</p>","blocks":""" + NoBlocks + "}", false],
        ["Umbraco.TrueFalse", null, true],
        ["Umbraco.TrueFalse", "false", false],
        ["Umbraco.TrueFalse", "true", false],
        ["Umbraco.Integer", null, true],
        ["Umbraco.Integer", "null", true],
        ["Umbraco.Integer", "0", false],
        ["Umbraco.ContentPicker", null, true],
        ["Umbraco.ContentPicker", "\"\"", true],
        ["Umbraco.ContentPicker", "\"KEY\"", false],
        ["Umbraco.MultiUrlPicker", null, true],
        ["Umbraco.MultiUrlPicker", "[]", true],
        ["Umbraco.MultiUrlPicker", """[{"type":"external","name":"a","url":"https://example.com","icon":"icon-link"}]""", false],
        ["Umbraco.MediaPicker3", null, true],
        ["Umbraco.MediaPicker3", "[]", true],
        ["Umbraco.MediaPicker3", """[{"key":"KEY","mediaKey":"KEY","mediaTypeAlias":"","crops":[],"focalPoint":null}]""", false],
        ["Umbraco.DropDown.Flexible", null, true],
        ["Umbraco.DropDown.Flexible", "[]", true],
        ["Umbraco.DropDown.Flexible", "[\"One\"]", false],
        ["Umbraco.DateTime", null, true],
        ["Umbraco.DateTime", "null", true],
        ["Umbraco.DateTime", "\"2026-12-28 00:00:00\"", false],
        ["Umbraco.DateOnly", null, true],
        ["Umbraco.DateOnly", "null", true],
        ["Umbraco.DateOnly", """{"date":"2026-12-28","timeZone":null}""", false],
        ["Umbraco.Tags", null, true],
        ["Umbraco.Tags", "[]", true],
        ["Umbraco.Tags", "[\"\"]", true],
        ["Umbraco.Tags", "[\"a\"]", false],
        ["Umbraco.BlockList", null, true],
        ["Umbraco.BlockList", "null", true],
        ["Umbraco.BlockList", NoBlocks, true],
        ["Umbraco.BlockList", NoBlocksInLayout, true],
        ["Umbraco.BlockList", """{"layout":{"Umbraco.BlockList":[{"contentKey":"KEY"}]},"contentData":[{"key":"KEY","contentTypeKey":"KEY","values":[]}],"settingsData":[],"expose":[{"contentKey":"KEY","culture":null,"segment":null}]}""", false],
    ];

    private static int number;

    /// <summary>
    /// A conditionally mandatory property without a value refuses the publish, and one with a value does not.
    /// </summary>
    /// <param name="editor">The alias of the property editor.</param>
    /// <param name="sent">The value as the backoffice sends it.</param>
    /// <param name="refused">Whether the publish is refused.</param>
    /// <returns>A task.</returns>
    [TestCaseSource(nameof(Cases))]
    public async Task What_is_empty_on_a_page(string editor, string? sent, bool refused)
    {
        (IContentType type, string? value) = await this.CreateTypeAsync(editor, sent, isElement: false);

        // With the toggle off nothing is mandatory, so the publish shows that the value itself is fine.
        await this.AssertPublishAsync(Document(type, Values(isOn: false, value)), refused: false);
        await this.AssertPublishAsync(Document(type, Values(isOn: true, value)), refused);
    }

    /// <summary>
    /// The same for a property in a block. Before it publishes, the backoffice asks for a validation of what it is about to
    /// save. That is where the path to the property comes from, and it judges the value as sent, not as stored.
    /// </summary>
    /// <param name="editor">The alias of the property editor.</param>
    /// <param name="sent">The value as the backoffice sends it.</param>
    /// <param name="refused">Whether the publish is refused.</param>
    /// <returns>A task.</returns>
    [TestCaseSource(nameof(Cases))]
    public async Task What_is_empty_in_a_block(string editor, string? sent, bool refused)
    {
        // The two answers differ for a toggle that is off, stored as 0, and for two empty values that are stored as null.
        bool marked = (editor, sent) switch
        {
            ("Umbraco.TrueFalse", "false") => true,
            ("Umbraco.Tags", "[\"\"]") => false,
            ("Umbraco.BlockList", NoBlocksInLayout) => false,
            _ => refused,
        };
        (IContentType element, string? value) = await this.CreateTypeAsync(editor, sent, isElement: true);
        IContentType type = await this.CreateContentTypeAsync(
            $"dtrEmpty{Interlocked.Increment(ref number)}",
            isElement: false,
            await this.CreateDataTypeAsync(Constants.PropertyEditors.Aliases.BlockList, element));

        await this.AssertPublishAsync(Document(type, [Value("value", Block(element, Values(isOn: false, value)))]), refused: false);
        JsonObject document = Document(type, [Value("value", Block(element, Values(isOn: true, value)))]);
        using HttpResponseMessage validated = await this.SendAsync(HttpMethod.Post, "/validate", document);
        string answer = await validated.Content.ReadAsStringAsync();
        string entry = sent is null ? "?(@.alias == 'value' && @.culture == null && @.segment == null)" : "1";
        Assert.That(validated.StatusCode, Is.EqualTo(marked ? HttpStatusCode.BadRequest : HttpStatusCode.OK), answer);
        Assert.That(
            marked ? JsonNode.Parse(answer)!["errors"]!.AsObject().Select(error => error.Key) : [],
            Is.EqualTo(marked ? new[] { $"$.values[0].value.contentData[0].values[{entry}].value" } : []));
        await this.AssertPublishAsync(document, refused);
    }

    private static JsonArray Values(bool isOn, string? value)
    {
        var values = new JsonArray(Value("toggle", isOn));
        if (value is not null)
        {
            values.Add(Value("value", JsonNode.Parse(value)));
        }

        return values;
    }

    private static JsonObject Value(string alias, JsonNode? value) =>
        new() { ["alias"] = alias, ["culture"] = null, ["segment"] = null, ["value"] = value };

    private static JsonObject Block(IContentType element, JsonArray values)
    {
        var key = Guid.NewGuid();
        return new JsonObject
        {
            ["layout"] = new JsonObject
            {
                [Constants.PropertyEditors.Aliases.BlockList] = new JsonArray(new JsonObject { ["contentKey"] = key }),
            },
            ["contentData"] = new JsonArray(new JsonObject { ["key"] = key, ["contentTypeKey"] = element.Key, ["values"] = values }),
            ["settingsData"] = new JsonArray(),
            ["expose"] = new JsonArray(new JsonObject { ["contentKey"] = key, ["culture"] = null, ["segment"] = null }),
        };
    }

    private static JsonObject Document(IContentType type, JsonArray values) => new()
    {
        ["id"] = Guid.NewGuid(),
        ["parent"] = null,
        ["documentType"] = new JsonObject { ["id"] = type.Key },
        ["template"] = null,
        ["values"] = values,
        ["variants"] = new JsonArray(new JsonObject { ["culture"] = null, ["segment"] = null, ["name"] = "Home" }),
    };

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, JsonObject json)
    {
        using var request = new HttpRequestMessage(method, new Uri("/umbraco/management/api/v1/document" + path, UriKind.Relative))
        {
            Content = new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        return await this.Client.SendAsync(request);
    }

    // Creates the document and publishes it, as the backoffice does.
    private async Task AssertPublishAsync(JsonObject document, bool refused)
    {
        Guid id = document["id"]!.GetValue<Guid>();
        using HttpResponseMessage created = await this.SendAsync(HttpMethod.Post, string.Empty, document);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created), await created.Content.ReadAsStringAsync());

        using HttpResponseMessage published = await this.SendAsync(
            HttpMethod.Put,
            $"/{id}/publish",
            new JsonObject { ["publishSchedules"] = new JsonArray(new JsonObject { ["culture"] = null }) });

        string answer = await published.Content.ReadAsStringAsync();
        Assert.That(published.StatusCode, Is.EqualTo(refused ? HttpStatusCode.BadRequest : HttpStatusCode.OK), answer);
        if (refused)
        {
            Assert.That(
                JsonNode.Parse(answer)!["invalidProperties"]!.AsArray().Select(alias => alias!.GetValue<string>()),
                Is.EqualTo(new[] { "value" }));
        }
    }

    // Creates a type with a toggle and a property that is mandatory while the toggle is on, and fills in the value.
    private async Task<(IContentType Type, string? Value)> CreateTypeAsync(string editor, string? sent, bool isElement)
    {
        string alias = $"dtrEmpty{Interlocked.Increment(ref number)}";
        await this.AuthenticateAsNewUserAsync(alias, Constants.Security.AdminGroupKey);
        IContentType inner = await this.CreateContentTypeAsync(alias + "Inner", isElement: true);
        Guid key = inner.Key;
        if (editor == Constants.PropertyEditors.Aliases.MediaPicker3)
        {
            IMediaService mediaService = this.GetRequiredService<IMediaService>();
            IMedia media = mediaService.CreateMedia(alias, Constants.System.Root, Constants.Conventions.MediaTypes.Folder);
            Assert.That(mediaService.Save(media).Success, Is.True);
            key = media.Key;
        }

        IContentType type = await this.CreateContentTypeAsync(alias, isElement, await this.CreateDataTypeAsync(editor, inner), withToggle: true);
        var rules = new DocTypeRuleSet();
        rules.Properties[type.PropertyTypes.Single(p => p.Alias == "value").Key] = new PropertyRules
        {
            MandatoryWhen =
            [
                new()
                {
                    Trigger = type.PropertyTypes.Single(p => p.Alias == "toggle").Key,
                    Comparison = ConditionComparison.Equals,
                    Value = "true",
                },
            ],
        };
        SaveRulesResult saved = await this.GetRequiredService<IDocTypeRulesService>().SaveAsync(type.Key, rules, CancellationToken.None);
        Assert.That(saved.Status, Is.EqualTo(SaveRulesStatus.Saved), string.Join(' ', saved.Errors));
        return (type, sent?.Replace("KEY", key.ToString(), StringComparison.Ordinal));
    }

    private async Task<IDataType> CreateDataTypeAsync(string editor, IContentType element)
    {
        IDataEditor dataEditor = this.GetRequiredService<PropertyEditorCollection>()[editor]!;
        var dataType = new DataType(dataEditor, this.GetRequiredService<IConfigurationEditorJsonSerializer>())
        {
            Name = $"{editor} {Guid.NewGuid()}",
            DatabaseType = ValueTypes.ToStorageType(dataEditor.GetValueEditor().ValueType),
            ConfigurationData = editor switch
            {
                "Umbraco.DropDown.Flexible" => new Dictionary<string, object> { ["items"] = new[] { "One" }, ["multiple"] = false },
                "Umbraco.BlockList" => new Dictionary<string, object>
                {
                    ["blocks"] = new[] { new BlockListConfiguration.BlockConfiguration { ContentElementTypeKey = element.Key } },
                },
                "Umbraco.Tags" => new Dictionary<string, object> { ["group"] = "default", ["storageType"] = "Json" },
                _ => [],
            },
        };
        var created = await this.GetRequiredService<IDataTypeService>().CreateAsync(dataType, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Status.ToString());
        return created.Result;
    }

    private async Task<IContentType> CreateContentTypeAsync(string alias, bool isElement, IDataType? value = null, bool withToggle = false)
    {
        IShortStringHelper shortStrings = this.GetRequiredService<IShortStringHelper>();
        var type = new ContentType(shortStrings, -1)
        {
            Alias = alias,
            Name = alias,
            Icon = "icon-document",
            AllowedAsRoot = !isElement,
            IsElement = isElement,
        };
        if (withToggle)
        {
            IDataType toggle = (await this.GetRequiredService<IDataTypeService>().GetAsync(Constants.DataTypes.Guids.CheckboxGuid))!;
            Assert.That(type.AddPropertyType(new PropertyType(shortStrings, toggle, "toggle") { Name = "toggle" }, "content", "Content"), Is.True);
        }

        if (value is not null)
        {
            Assert.That(type.AddPropertyType(new PropertyType(shortStrings, value, "value") { Name = "value" }, "content", "Content"), Is.True);
        }

        var created = await this.GetRequiredService<IContentTypeService>().CreateAsync(type, Constants.Security.SuperUserKey);
        Assert.That(created.Success, Is.True, created.Result.ToString());
        return type;
    }
}
