// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using Umbraco.Cms.Core.Models;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// A block for the tests, and the values that hold blocks, in the form the backoffice sends them.
/// </summary>
/// <param name="Type">The element type.</param>
/// <param name="Values">The values.</param>
internal sealed record TestBlock(IContentType Type, params TestBlockValue[] Values)
{
    /// <summary>
    /// Gets the key of the block.
    /// </summary>
    public Guid Key { get; } = Guid.NewGuid();

    /// <summary>
    /// Gets the settings, which are a block without a layout of their own.
    /// </summary>
    public TestBlock? Settings { get; init; }

    /// <summary>
    /// Gets the blocks in the area of a block in a block grid.
    /// </summary>
    public TestBlock[] Area { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the layout has the block.
    /// </summary>
    public bool InLayout { get; init; } = true;

    /// <summary>
    /// Gets the languages the block is exposed in; null is "without a language".
    /// </summary>
    public string?[] Exposed { get; init; } = [null];

    /// <summary>
    /// Builds a block value.
    /// </summary>
    /// <param name="editor">The alias of the property editor, which is in the layout.</param>
    /// <param name="blocks">The blocks at the top level.</param>
    /// <returns>The value as JSON.</returns>
    public static string Value(string editor, params TestBlock[] blocks) =>
        Node(editor, blocks).ToJsonString();

    /// <summary>
    /// Builds a rich text value.
    /// </summary>
    /// <param name="blocks">The blocks.</param>
    /// <returns>The value as JSON.</returns>
    public static string RichText(params TestBlock[] blocks) =>
        new JsonObject { ["markup"] = "<p>Text</p>", ["blocks"] = Node("Umbraco.RichText", blocks) }.ToJsonString();

    /// <summary>
    /// Builds a block value.
    /// </summary>
    /// <param name="editor">The alias of the property editor, which is in the layout.</param>
    /// <param name="blocks">The blocks at the top level.</param>
    /// <returns>The value as an object, which a nested value is in the backoffice.</returns>
    public static JsonNode Node(string editor, params TestBlock[] blocks)
    {
        TestBlock[] all = [.. blocks.SelectMany(block => block.Area.Prepend(block))];
        return JsonSerializer.SerializeToNode(new
        {
            layout = new Dictionary<string, object> { [editor] = blocks.Where(block => block.InLayout).Select(Layout) },
            contentData = all.Select(Data),
            settingsData = all.Select(block => block.Settings).OfType<TestBlock>().Select(Data),
            expose = all.SelectMany(block => block.Exposed.Select(culture => new { contentKey = block.Key, culture, segment = (string?)null })),
        })!;
    }

    private static object Layout(TestBlock block) => new
    {
        contentKey = block.Key,
        settingsKey = block.Settings?.Key,
        columnSpan = 12,
        rowSpan = 1,
        areas = block.Area.Length == 0 ? [] : new[] { new { key = Guid.NewGuid(), items = block.Area.Select(Layout) } },
    };

    private static object Data(TestBlock block) => new
    {
        key = block.Key,
        contentTypeKey = block.Type.Key,
        values = block.Values.Select(value => new { alias = value.Alias, value = value.Value, culture = value.Culture, segment = (string?)null }),
    };
}
