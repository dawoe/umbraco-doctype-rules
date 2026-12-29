// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Cache.PropertyEditors;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Serialization;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="BlockMandatoryWalker"/>. The element type has a toggle <c>toggle</c>, a text <c>text</c> that is
/// mandatory while the toggle is on, and a block list <c>nested</c>.
/// </summary>
[TestFixture]
internal sealed class BlockMandatoryWalkerTests
{
    private const string BlockList = Constants.PropertyEditors.Aliases.BlockList;
    private const string BlockGrid = Constants.PropertyEditors.Aliases.BlockGrid;
    private const string SingleBlock = Constants.PropertyEditors.Aliases.SingleBlock;
    private const string RichText = Constants.PropertyEditors.Aliases.RichText;
    private const string TextEditor = "Umbraco.TextBox";
    private const string Danish = "da";
    private const string English = "en-US";

    private static readonly TestBlockValue On = new("toggle", true);
    private static readonly TestBlockValue Off = new("toggle", false);
    private static readonly TestBlockValue Empty = new("text", string.Empty);
    private static readonly TestBlockValue Filled = new("text", "filled");
    private static readonly PropertyValidationContext DefaultLanguage = Context(null, English);

    private readonly Dictionary<Guid, Dictionary<Guid, EffectivePropertyRules>> rules = [];
    private readonly List<ContentType> elementTypes = [];
    private Mock<IDocTypeRulesService> rulesService = null!;
    private Mock<ILogger<ConditionalMandatoryRules>> logger = null!;
    private ContentSettings settings = null!;
    private ContentType element = null!;

    /// <summary>
    /// Creates the element type.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.rules.Clear();
        this.elementTypes.Clear();
        this.settings = new ContentSettings();
        this.logger = new Mock<ILogger<ConditionalMandatoryRules>>();
        this.rulesService = new Mock<IDocTypeRulesService>();
        this.rulesService
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> keys, IReadOnlyCollection<string> _, CancellationToken _) =>
                [new EffectiveRules(keys.Single(), new DocumentRules(), this.rules.GetValueOrDefault(keys.Single()) ?? [], [])]);
        this.element = this.ElementType("element");
    }

    /// <summary>
    /// Only Umbraco's block editors and the rich text editor hold blocks.
    /// </summary>
    /// <param name="alias">The property editor.</param>
    /// <param name="expected">Whether it holds blocks.</param>
    [TestCase(BlockList, true)]
    [TestCase(BlockGrid, true)]
    [TestCase(SingleBlock, true)]
    [TestCase(RichText, true)]
    [TestCase(TextEditor, false)]
    [TestCase("Umbraco.MediaPicker3", false)]
    public void Block_editors_are_known(string alias, bool expected) =>
        Assert.That(BlockMandatoryWalker.IsBlockEditor(alias), Is.EqualTo(expected));

    /// <summary>
    /// The path has the number of the block and of the value.
    /// </summary>
    /// <param name="editor">The property editor.</param>
    [TestCase(BlockList)]
    [TestCase(BlockGrid)]
    [TestCase(SingleBlock)]
    public void An_empty_text_in_the_second_block_is_found(string editor)
    {
        string value = TestBlock.Value(editor, new TestBlock(this.element, Off, Empty), new TestBlock(this.element, On, Empty));

        BlockFinding finding = this.Find(editor, value).Single();

        Assert.That(finding.JsonPath, Is.EqualTo("contentData[1].values[1].value"));
        Assert.That(finding.Results.Select(r => r.ErrorMessage), Is.EqualTo(new[] { "missing" }));
        Assert.That(this.Walker().HasMissing(editor, value, DefaultLanguage), Is.True);
    }

    /// <summary>
    /// A text that was not sent has the path Umbraco gives a missing value.
    /// </summary>
    [Test]
    public void A_text_without_a_value_is_found()
    {
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, On));

        Assert.That(
            this.Paths(BlockList, value),
            Is.EqualTo(new[] { "contentData[0].values[?(@.alias == 'text' && @.culture == null && @.segment == null)].value" }));
    }

    /// <summary>
    /// Nothing is found while the toggle is off or the text is filled.
    /// </summary>
    [Test]
    public void Nothing_is_found_when_nothing_is_missing()
    {
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, Off, Empty), new TestBlock(this.element, On, Filled));

        this.AssertNothing(BlockList, value);
    }

    /// <summary>
    /// Umbraco does not number a block that is not exposed or not in the layout, and does not validate it.
    /// </summary>
    [Test]
    public void Blocks_that_are_not_shown_do_not_count()
    {
        TestBlock hidden = new(this.element, On, Empty) { Exposed = [] };
        TestBlock removed = new(this.element, On, Empty) { InLayout = false };
        TestBlock unknown = new(Type("gone"), On, Empty);

        this.AssertNothing(BlockList, TestBlock.Value(BlockList, hidden, removed, unknown));
        Assert.That(
            this.Paths(BlockList, TestBlock.Value(BlockList, hidden, removed, unknown, new TestBlock(this.element, On, Empty))),
            Is.EqualTo(new[] { "contentData[0].values[1].value" }));
    }

    /// <summary>
    /// Umbraco removes values of properties that do not exist any more before it numbers the values.
    /// </summary>
    [Test]
    public void A_value_without_a_property_does_not_count()
    {
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, new TestBlockValue("gone", 1), On, Empty));

        Assert.That(this.Paths(BlockList, value), Is.EqualTo(new[] { "contentData[0].values[1].value" }));
    }

    /// <summary>
    /// Settings are judged on their own values and numbered on their own.
    /// </summary>
    [Test]
    public void Settings_are_judged_on_their_own_values()
    {
        string value = TestBlock.Value(
            BlockList,
            new TestBlock(this.element, On, Filled),
            new TestBlock(this.element, Off, Empty) { Settings = new TestBlock(this.element, On, Empty) },
            new TestBlock(this.element, On, Filled) { Settings = new TestBlock(this.element, Off, Empty) },
            new TestBlock(this.element, On, Empty) { Settings = new TestBlock(this.element, On, Empty), Exposed = [] });

        Assert.That(this.Paths(BlockList, value), Is.EqualTo(new[] { "settingsData[0].values[1].value" }));
    }

    /// <summary>
    /// The blocks of a rich text are one level deeper.
    /// </summary>
    [Test]
    public void Blocks_in_a_rich_text_have_their_own_path()
    {
        string value = TestBlock.RichText(new TestBlock(this.element, On, Empty) { Settings = new TestBlock(this.element, On, Empty) });

        Assert.That(
            this.Paths(RichText, value),
            Is.EqualTo(new[] { "blocks.contentData[0].values[1].value", "blocks.settingsData[0].values[1].value" }));
        Assert.That(this.Walker().HasMissing(RichText, value, DefaultLanguage), Is.True);
    }

    /// <summary>
    /// A path that is reported already is not reported again, because Umbraco's controller cannot handle that.
    /// </summary>
    [Test]
    public void A_reported_path_is_skipped()
    {
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, On, Empty), new TestBlock(this.element, On, Empty));
        HashSet<string> skip = ["contentData[0].values[1].value"];

        IReadOnlyList<BlockFinding> findings = this.Walker().Find(BlockList, value, DefaultLanguage, skip);

        Assert.That(findings.Select(f => f.JsonPath), Is.EqualTo(new[] { "contentData[1].values[1].value" }));
        Assert.That(skip, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Every language is numbered on its own, so two blocks can get the same path. It is reported once.
    /// </summary>
    [Test]
    public void Two_blocks_with_the_same_path_are_reported_once()
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        TestBlock In(string culture) =>
            new(varying, new("toggle", true, culture), new("text", string.Empty, culture)) { Exposed = [culture] };

        Assert.That(
            this.Paths(BlockList, TestBlock.Value(BlockList, In(English), In(Danish)), Context(null, English, Danish)),
            Is.EqualTo(new[] { "contentData[0].values[1].value" }));
    }

    /// <summary>
    /// With values per language, each language is judged on its own values.
    /// </summary>
    /// <param name="culture">The language of the context.</param>
    /// <param name="validated">The languages that are validated.</param>
    /// <param name="found">Whether the Danish text is found.</param>
    [TestCase(null, new[] { English, Danish }, true)]
    [TestCase(null, new[] { English }, false)]
    [TestCase(Danish, new string[0], true)]
    [TestCase(English, new string[0], false)]
    [TestCase("*", new string[0], true)]
    [TestCase(null, new string[0], false)]
    public void A_language_is_judged_on_its_own_values(string? culture, string[] validated, bool found)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        string value = TestBlock.Value(
            BlockList,
            new TestBlock(
                varying,
                new("toggle", false, English),
                new("text", string.Empty, English),
                new("toggle", true, Danish),
                new("text", string.Empty, Danish))
            {
                Exposed = [English, Danish],
            });
        PropertyValidationContext context = Context(culture, validated);

        Assert.That(this.Paths(BlockList, value, context), Is.EqualTo(found ? new[] { "contentData[0].values[3].value" } : []));
        Assert.That(this.Walker().HasMissing(BlockList, value, context), Is.EqualTo(found));
    }

    /// <summary>
    /// On a page without languages, the value of a varying property is the one the website shows: without a language or in
    /// the default language, and the last one when there are both.
    /// </summary>
    /// <param name="cultures">The languages of the texts, the first of which is empty and the others filled.</param>
    /// <param name="exposed">The languages the block is exposed in.</param>
    /// <param name="found">Whether the text is missing.</param>
    [TestCase(new string?[] { null }, new string?[] { null }, true)]
    [TestCase(new string?[] { null }, new string?[] { null, English }, true)]
    [TestCase(new string?[] { English }, new string?[] { English }, true)]
    [TestCase(new string?[] { English }, new string?[] { null }, true)]
    [TestCase(new string?[] { English, null }, new string?[] { null }, false)]
    [TestCase(new string?[] { null, English }, new string?[] { null }, false)]
    [TestCase(new string?[] { null, Danish }, new string?[] { null }, true)]
    [TestCase(new string?[] { Danish, null }, new string?[] { null }, false)]
    [TestCase(new string?[] { null }, new string?[] { Danish }, false)]
    public void A_page_without_languages_has_one_value(string?[] cultures, string?[] exposed, bool found)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        TestBlockValue[] texts = [.. cultures.Select((culture, index) => new TestBlockValue("text", index == 0 ? string.Empty : "filled", culture))];
        TestBlock block = new(varying, [new("toggle", true), .. texts]) { Exposed = exposed };

        Assert.That(this.HasMissingWithoutLanguages(BlockList, TestBlock.Value(BlockList, block)), Is.EqualTo(found));
        Assert.That(this.Walker().HasMissing(BlockList, TestBlock.Value(BlockList, block), PropertyValidationContext.Empty()), Is.False);
    }

    /// <summary>
    /// On a page without languages, the trigger is read by the same rule as the text.
    /// </summary>
    /// <param name="first">The language of the first toggle, which is on.</param>
    /// <param name="second">The language of the second toggle, which is off.</param>
    /// <param name="found">Whether the text is missing.</param>
    [TestCase(null, Danish, true)]
    [TestCase(English, Danish, true)]
    [TestCase(null, English, false)]
    [TestCase(English, null, false)]
    [TestCase(Danish, null, false)]
    public void A_page_without_languages_has_one_trigger(string? first, string? second, bool found)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        TestBlock block = new(varying, new("toggle", true, first), new("toggle", false, second), Empty);

        Assert.That(this.HasMissingWithoutLanguages(BlockList, TestBlock.Value(BlockList, block)), Is.EqualTo(found));
    }

    /// <summary>
    /// On a page without languages, varying settings, blocks in an area and blocks in blocks are judged too.
    /// </summary>
    /// <param name="place">Where the empty text is.</param>
    [Test]
    public void A_page_without_languages_is_judged_at_every_depth([Values("settings", "area", "nested", "nested in default")] string place)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        TestBlock empty = new(varying, On, Empty);
        TestBlock block = place switch
        {
            "settings" => new(varying, On, Filled) { Settings = empty },
            "area" => new(varying, On, Filled) { Area = [empty] },
            _ => new(varying, On, Filled, new("nested", TestBlock.Value(BlockList, empty), place == "nested" ? null : English)),
        };

        Assert.That(this.HasMissingWithoutLanguages(BlockGrid, TestBlock.Value(BlockGrid, block)), Is.True);
    }

    /// <summary>
    /// On a page with languages, the type of the block around it decides whether a nested block has values per language.
    /// </summary>
    /// <param name="outerVaries">Whether the type of the outer block varies.</param>
    /// <param name="culture">The language of the nested values and their block.</param>
    /// <param name="judgeInvariant">Whether the values without a language go live.</param>
    /// <param name="found">Whether the text is missing.</param>
    [TestCase(false, null, true, true)]
    [TestCase(false, English, true, true)]
    [TestCase(false, Danish, true, false)]
    [TestCase(false, null, false, false)]
    [TestCase(false, English, false, false)]
    [TestCase(true, null, true, false)]
    [TestCase(true, English, true, true)]
    [TestCase(true, Danish, true, true)]
    public void The_block_around_it_decides_whether_a_nested_block_has_languages(bool outerVaries, string? culture, bool judgeInvariant, bool found)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);

        // The nested block value itself is shared by the languages.
        ContentType outer = this.ElementType("outer", outerVaries ? ContentVariation.Culture : ContentVariation.Nothing);
        TestBlock inner = new(varying, new("toggle", true, culture), new("text", string.Empty, culture)) { Exposed = [culture] };
        string value = TestBlock.Value(
            BlockList,
            new TestBlock(outer, new TestBlockValue("nested", TestBlock.Value(BlockList, inner))) { Exposed = [null, English, Danish] });

        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, English, Danish), judgeInvariant), Is.EqualTo(found));
    }

    /// <summary>
    /// In a nested block with one value for a varying property, the value in the default language counts only when that
    /// language goes live. A value without a language goes live with every language here. The Danish values are fine.
    /// </summary>
    /// <param name="toggle">The language of the toggle, which is on, or "none" when there is no toggle but the Danish one.</param>
    /// <param name="text">The language of the empty text, or "none" when there is no text but the Danish one.</param>
    /// <param name="validated">The language that is published.</param>
    /// <param name="found">Whether the text is missing.</param>
    [TestCase(English, English, Danish, false)]
    [TestCase(English, English, English, true)]
    [TestCase(null, null, Danish, true)]
    [TestCase(null, null, English, true)]
    [TestCase(English, null, Danish, false)]
    [TestCase(English, null, English, true)]
    [TestCase(null, English, Danish, false)]
    [TestCase(null, English, English, true)]
    [TestCase(null, "none", Danish, false)]
    [TestCase(null, "none", English, true)]
    public void A_draft_in_the_default_language_counts_when_it_goes_live(string? toggle, string? text, string validated, bool found)
    {
        List<TestBlockValue> values = [new("toggle", true, Danish), new("text", "filled", Danish)];
        values.AddRange(toggle == "none" ? [] : [new("toggle", true, toggle)]);
        values.AddRange(text == "none" ? [] : [new("text", string.Empty, text)]);

        Assert.That(this.HasMissingInNested(Context(null, validated), [null, English, Danish], [.. values]), Is.EqualTo(found));
    }

    /// <summary>
    /// A trigger in the default language is not empty because that language is not published.
    /// </summary>
    /// <param name="toggle">The language of the toggle, which is on.</param>
    /// <param name="exposed">The languages the block is exposed in.</param>
    /// <param name="validated">The language that is published.</param>
    /// <param name="found">Whether the empty text without a language is missing.</param>
    [TestCase(English, new string?[] { null }, Danish, false)]
    [TestCase(Danish, new string?[] { null }, Danish, false)]
    [TestCase(Danish, new string?[] { null }, English, true)]
    [TestCase("none", new string?[] { null }, Danish, true)]
    [TestCase("none", new string?[] { English }, Danish, false)]
    [TestCase("none", new string?[] { English }, English, true)]
    public void A_trigger_that_does_not_go_live_is_not_empty(string toggle, string?[] exposed, string validated, bool found)
    {
        TestBlockValue[] values = toggle == "none" ? [Empty] : [new("toggle", true, toggle), Empty];

        Assert.That(this.HasMissingInNested(Context(null, validated), exposed, values, ConditionComparison.IsEmpty), Is.EqualTo(found));
    }

    /// <summary>
    /// The conditions that show a property follow the same rule as those that make it mandatory.
    /// </summary>
    /// <param name="validated">The language that is published.</param>
    /// <param name="found">Whether the text is missing.</param>
    [TestCase(Danish, false)]
    [TestCase(English, true)]
    public void A_text_that_only_a_draft_shows_is_not_missing(string validated, bool found)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        EffectivePropertyRules textRules = this.rules[varying.Key].Values.Single();
        textRules.ShowWhen = textRules.MandatoryWhen;
        textRules.MandatoryWhen =
        [
            new()
            {
                TriggerAlias = "nested",
                Kind = TriggerKind.Other,
                Comparison = ConditionComparison.IsEmpty,
                VariesByCulture = true,
                TriggerVariesByCulture = true,
            },
        ];
        string nested = TestBlock.Value(BlockList, new TestBlock(varying, new("toggle", true, English), Empty));
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, new TestBlockValue("nested", nested)));

        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, validated)), Is.EqualTo(found));
    }

    /// <summary>
    /// The value of one language goes live as a whole, also what it holds in the default language.
    /// </summary>
    /// <param name="culture">The language of the context.</param>
    [TestCase(Danish)]
    [TestCase("*")]
    public void Everything_in_the_value_of_a_language_goes_live(string culture) =>
        Assert.That(
            this.HasMissingInNested(Context(culture, culture), [English], [new("toggle", true, English), new("text", string.Empty, English)]),
            Is.True);

    /// <summary>
    /// The same for a value of one language inside a block.
    /// </summary>
    [Test]
    public void Everything_in_the_value_of_a_language_in_a_block_goes_live()
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        TestBlock inner = new(varying, new("toggle", true, English), new("text", string.Empty, English)) { Exposed = [English] };
        TestBlock middle = new(this.element, new TestBlockValue("nested", TestBlock.Value(BlockList, inner)));
        TestBlock outer = new(varying, new TestBlockValue("nested", TestBlock.Value(BlockList, middle), Danish)) { Exposed = [Danish] };

        Assert.That(this.Walker().HasMissing(BlockList, TestBlock.Value(BlockList, outer), Context(null, Danish)), Is.True);
    }

    /// <summary>
    /// A nested value the website does not show on a page without languages does not count.
    /// </summary>
    [Test]
    public void A_nested_value_of_another_language_does_not_count_without_languages()
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        string nested = TestBlock.Value(BlockList, new TestBlock(varying, On, Empty));

        Assert.That(
            this.HasMissingWithoutLanguages(BlockList, TestBlock.Value(BlockList, new TestBlock(varying, new TestBlockValue("nested", nested, Danish)))),
            Is.False);
        Assert.That(
            this.HasMissingWithoutLanguages(
                BlockList,
                TestBlock.Value(BlockList, new TestBlock(varying, new("nested", nested, English), new("nested", null)))),
            Is.False);
    }

    /// <summary>
    /// Umbraco validates an invariant property in a block only with the default language, or when every language may edit
    /// it. When the whole page is published it counts.
    /// </summary>
    /// <param name="language">The language that is validated.</param>
    /// <param name="allowed">Whether every language may edit invariant properties.</param>
    /// <param name="found">Whether the text gets a path.</param>
    [TestCase(Danish, false, false)]
    [TestCase(Danish, true, true)]
    [TestCase(English, false, true)]
    [TestCase("EN-us", false, true)]
    public void An_invariant_property_gets_a_path_when_Umbraco_validates_it(string language, bool allowed, bool found)
    {
        this.settings.AllowEditInvariantFromNonDefault = allowed;
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, On, Empty) { Exposed = [English, Danish] });

        Assert.That(this.Paths(BlockList, value, Context(null, language)), Has.Length.EqualTo(found ? 1 : 0));
        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, language)), Is.True);
        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, language), judgeInvariant: false), Is.False);
    }

    /// <summary>
    /// Umbraco validates an invariant block value with every language, also one inside a block.
    /// </summary>
    [Test]
    public void An_invariant_block_value_in_a_block_is_always_judged()
    {
        this.AddRule(this.element, "nested");
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, On, Filled, new("nested", null)));

        Assert.That(this.Paths(BlockList, value, Context(null, Danish)), Is.EqualTo(new[] { "contentData[0].values[2].value" }));
        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, Danish), judgeInvariant: false), Is.True);
    }

    /// <summary>
    /// Only the check without paths looks inside nested block values, sent as an object or stored as text.
    /// </summary>
    /// <param name="asText">Whether the nested value is text.</param>
    [Test]
    public void A_nested_block_is_found_without_a_path([Values] bool asText)
    {
        TestBlock inner = new(this.element, On, Empty);
        object nested = asText ? TestBlock.Value(BlockList, inner) : TestBlock.Node(BlockList, inner);
        TestBlock inArea = new(this.element, On, Filled, new("nested", nested));
        string value = TestBlock.Value(BlockGrid, new TestBlock(this.element, On, Filled) { Area = [inArea] });

        Assert.That(this.Paths(BlockGrid, value), Is.Empty);
        Assert.That(this.Walker().HasMissing(BlockGrid, value, DefaultLanguage), Is.True);
    }

    /// <summary>
    /// The value of one language is published as a whole, so the invariant values inside it count with that language.
    /// </summary>
    [Test]
    public void Invariant_values_inside_the_value_of_a_language_count()
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        string nested = TestBlock.Value(BlockList, new TestBlock(this.element, On, Empty));
        string value = TestBlock.Value(BlockList, new TestBlock(varying, new TestBlockValue("nested", nested, Danish)) { Exposed = [English, Danish] });

        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, Danish), judgeInvariant: false), Is.True);
        Assert.That(this.Walker().HasMissing(BlockList, value, Context(null, English), judgeInvariant: false), Is.False);
    }

    /// <summary>
    /// Umbraco does not validate the settings of a block in an area of a block grid, so there is no path for them.
    /// </summary>
    [Test]
    public void Settings_in_an_area_are_found_without_a_path()
    {
        TestBlock inArea = new(this.element, On, Filled) { Settings = new TestBlock(this.element, On, Empty) };
        string value = TestBlock.Value(BlockGrid, new TestBlock(this.element, On, Filled) { Area = [inArea] });

        Assert.That(this.Paths(BlockGrid, value), Is.Empty);
        Assert.That(this.Walker().HasMissing(BlockGrid, value, DefaultLanguage), Is.True);
    }

    /// <summary>
    /// A block value without blocks is empty for a condition, also when it is sent as an object.
    /// </summary>
    /// <param name="hasBlock">Whether the trigger has a block.</param>
    [Test]
    public void A_block_value_can_be_the_trigger([Values] bool hasBlock)
    {
        this.rules[this.element.Key].Values.Single().MandatoryWhen =
            [new() { TriggerAlias = "nested", Kind = TriggerKind.Other, Comparison = ConditionComparison.IsNotEmpty }];
        TestBlock[] nested = hasBlock ? [new TestBlock(this.element, Filled)] : [];
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, Empty, new("nested", TestBlock.Node(BlockList, nested))));

        Assert.That(this.Paths(BlockList, value), Has.Length.EqualTo(hasBlock ? 1 : 0));
    }

    /// <summary>
    /// A value that is not a block value has no blocks.
    /// </summary>
    /// <param name="editor">The property editor.</param>
    /// <param name="value">The value.</param>
    [Test]
    public void An_unreadable_value_has_no_findings(
        [Values(BlockList, BlockGrid, SingleBlock, RichText, TextEditor)] string editor,
        [Values(null, "", " ", "not json", "{", "{}", "[]", "null", "{\"contentData\":null}", "{\"contentData\":[{}]}", "{\"markup\":\"\",\"blocks\":null}", "{\"blocks\":{}}")] string? value) =>
        this.AssertNothing(editor, value);

    /// <summary>
    /// A block whose element type is gone or has no rules is left alone.
    /// </summary>
    [Test]
    public void A_block_without_rules_has_no_findings()
    {
        ContentType without = this.ElementType("without");
        this.rules.Remove(without.Key);

        this.AssertNothing(BlockList, TestBlock.Value(BlockList, new TestBlock(Type("gone"), On, Empty)));
        this.AssertNothing(BlockList, TestBlock.Value(BlockList, new TestBlock(without, On, Empty)));
    }

    /// <summary>
    /// The rules of an element type are read once per validation call.
    /// </summary>
    [Test]
    public void The_rules_of_a_type_are_read_once()
    {
        TestBlock[] blocks = [new(this.element, On, Filled), new(this.element, On, Filled), new(this.element, On, Filled)];

        this.Find(BlockList, TestBlock.Value(BlockList, blocks));

        this.rulesService.Verify(
            s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Rules that cannot be read are logged once, however many element types there are, and nothing is found.
    /// </summary>
    [Test]
    public void Unreadable_rules_are_logged_once()
    {
        this.rulesService
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no table"));
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, On, Empty), new TestBlock(this.ElementType("other"), On, Empty));

        Assert.That(this.Find(BlockList, value), Is.Empty);

        this.logger.Verify(
            l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    private static PropertyValidationContext Context(string? culture, params string[] validated) => new()
    {
        Culture = culture,
        Segment = null,
        CulturesBeingValidated = validated,
        SegmentsBeingValidated = [],
    };

    private static IDataEditor Editor(string alias, bool merges)
    {
        var editor = new Mock<IDataEditor>();
        editor.SetupGet(e => e.Alias).Returns(alias);
        editor.Setup(e => e.CanMergePartialPropertyValues(It.IsAny<IPropertyType>()))
            .Returns((IPropertyType type) => merges && type.Variations == ContentVariation.Nothing);
        return editor.Object;
    }

    private ContentType ElementType(
        string alias,
        ContentVariation variations = ContentVariation.Nothing,
        ContentVariation properties = ContentVariation.Nothing)
    {
        ContentType type = Type(alias, variations);
        Add(type, "toggle", "Umbraco.TrueFalse", properties);
        Add(type, "text", TextEditor, properties);
        Add(type, "nested", BlockList, properties);
        this.elementTypes.Add(type);
        this.rules[type.Key] = [];
        this.AddRule(type, "text");
        return type;
    }

    private void AddRule(ContentType type, string alias)
    {
        IPropertyType property = type.PropertyTypes.Single(p => p.Alias == alias);
        bool varies = property.Variations == ContentVariation.Culture;
        this.rules[type.Key][property.Key] = new EffectivePropertyRules
        {
            MandatoryWhen =
            [
                new()
                {
                    TriggerAlias = "toggle",
                    Kind = TriggerKind.Boolean,
                    Comparison = ConditionComparison.Equals,
                    Value = "true",
                    VariesByCulture = varies,
                    TriggerVariesByCulture = varies,
                },
            ],
        };
    }

    private IReadOnlyList<BlockFinding> Find(string editor, object? value, PropertyValidationContext? context = null) =>
        this.Walker().Find(editor, value, context ?? DefaultLanguage, new HashSet<string>());

    private string[] Paths(string editor, object? value, PropertyValidationContext? context = null) =>
        [.. this.Find(editor, value, context).Select(finding => finding.JsonPath)];

    // The values are in a block that varies, inside a block that does not.
    private bool HasMissingInNested(
        PropertyValidationContext context,
        string?[] exposed,
        TestBlockValue[] values,
        ConditionComparison? comparison = null)
    {
        ContentType varying = this.ElementType("varying", ContentVariation.Culture, ContentVariation.Culture);
        if (comparison is { } other)
        {
            EffectiveCondition condition = this.rules[varying.Key].Values.Single().MandatoryWhen!.Single();
            condition.Kind = TriggerKind.Other;
            condition.Comparison = other;
            condition.Value = null;
        }

        string nested = TestBlock.Value(BlockList, new TestBlock(varying, values) { Exposed = exposed });
        string value = TestBlock.Value(BlockList, new TestBlock(this.element, new TestBlockValue("nested", nested)));
        return this.Walker().HasMissing(BlockList, value, context);
    }

    private bool HasMissingWithoutLanguages(string editor, string value) =>
        this.Walker().HasMissing(editor, value, PropertyValidationContext.Empty(), hasLanguages: false);

    private void AssertNothing(string editor, object? value)
    {
        Assert.That(this.Find(editor, value), Is.Empty);
        Assert.That(this.Walker().HasMissing(editor, value, DefaultLanguage), Is.False);
    }

    private BlockMandatoryWalker Walker()
    {
        var store = new Mock<IDocTypeRulesStore>();
        store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, DocTypeRuleSet?>
            {
                [Guid.NewGuid()] = new() { Properties = new() { [Guid.NewGuid()] = new() { MandatoryWhen = [new RuleCondition()] } } },
            });
        var mandatoryRules = new ConditionalMandatoryRules(
            new Lazy<IDocTypeRulesService>(this.rulesService.Object),
            store.Object,
            new DocTypeRulesCache(new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance))),
            new ContentTypeChanges(),
            Mock.Of<IRuntimeState>(r => r.Level == RuntimeLevel.Run && r.Reason == RuntimeLevelReason.Run),
            new RulesStartupState(),
            TimeProvider.System,
            this.logger.Object);

        var original = new Mock<IPropertyValidationService>();
        original
            .Setup(o => o.ValidatePropertyValue(
                It.IsAny<IDataEditor>(),
                It.IsAny<IDataType>(),
                It.IsAny<object?>(),
                It.IsAny<bool>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<PropertyValidationContext>()))
            .Returns((IDataEditor _, IDataType _, object? value, bool required, string? _, string? _, string? _, PropertyValidationContext _) =>
                required && string.IsNullOrEmpty(value?.ToString()) ? [new ValidationResult("missing")] : []);
        var dataTypes = new Mock<IDataTypeService>();
        dataTypes.Setup(d => d.GetAsync(It.IsAny<Guid>())).ReturnsAsync(Mock.Of<IDataType>());
        var elements = new Mock<IBlockEditorElementTypeCache>();
        elements
            .Setup(e => e.GetMany(It.IsAny<IEnumerable<Guid>>()))
            .Returns((IEnumerable<Guid> keys) => this.elementTypes.Where(type => keys.Contains(type.Key)));

        IDataEditor[] editors = [Editor(TextEditor, false), Editor(BlockList, true)];
        return new BlockMandatoryWalker(
            new MandatoryRulesLookup(mandatoryRules),
            new MandatoryValueCheck(original.Object, new PropertyEditorCollection(new DataEditorCollection(() => editors)), dataTypes.Object),
            elements.Object,
            new SystemTextJsonSerializer(new DefaultJsonSerializerEncoderFactory()),
            new Lazy<string>(English),
            Options.Create(this.settings));
    }
}
