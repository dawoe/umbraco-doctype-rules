// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache.PropertyEditors;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Blocks;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.Validation;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Finds the empty properties in the blocks of a value that a rule makes mandatory. It visits the blocks in the order and
/// with the numbering of Umbraco's <c>BlockEditorValidatorBase</c>, because the backoffice finds the block by its number.
/// A value that is not a block value has no blocks. Create one per validation call.
/// </summary>
/// <param name="rules">The rules during this validation call.</param>
/// <param name="valueCheck">Asks Umbraco what is empty.</param>
/// <param name="elementTypes">The element types.</param>
/// <param name="serializer">Umbraco's serializer.</param>
/// <param name="languages">The languages.</param>
/// <param name="contentSettings">Umbraco's content settings.</param>
internal sealed class BlockMandatoryWalker(
    MandatoryRulesLookup rules,
    MandatoryValueCheck valueCheck,
    IBlockEditorElementTypeCache elementTypes,
    IJsonSerializer serializer,
    ILanguageService languages,
    IOptions<ContentSettings> contentSettings)
{
    private static readonly FrozenSet<string> BlockEditors = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        Constants.PropertyEditors.Aliases.BlockList,
        Constants.PropertyEditors.Aliases.BlockGrid,
        Constants.PropertyEditors.Aliases.SingleBlock,
        Constants.PropertyEditors.Aliases.RichText);

    private readonly Dictionary<Guid, (IPropertyType PropertyType, EffectivePropertyRules Rules)[]> judged = [];
    private readonly Dictionary<Guid, bool> varying = [];
    private readonly Lazy<string> defaultLanguage = new(() => languages.GetDefaultIsoCodeAsync().GetAwaiter().GetResult());

    /// <summary>
    /// Answers whether the values of a property editor can hold blocks.
    /// </summary>
    /// <param name="propertyEditorAlias">The alias of the property editor.</param>
    /// <returns>Whether it is one of Umbraco's block editors or the rich text editor.</returns>
    public static bool IsBlockEditor(string propertyEditorAlias) => BlockEditors.Contains(propertyEditorAlias);

    /// <summary>
    /// Finds the empty properties in the blocks of a value, but not in the blocks inside those blocks: Umbraco validates
    /// the value of every property in a block by itself. An invariant property counts only when Umbraco would validate it.
    /// </summary>
    /// <param name="propertyEditorAlias">The alias of the property editor.</param>
    /// <param name="value">The value.</param>
    /// <param name="context">The context Umbraco validates the value in.</param>
    /// <param name="skip">The paths that are reported already; each path can be reported only once.</param>
    /// <returns>The findings, with a different path each.</returns>
    public IReadOnlyList<BlockFinding> Find(
        string propertyEditorAlias,
        object? value,
        PropertyValidationContext context,
        ISet<string> skip)
    {
        if (this.Read(propertyEditorAlias, value) is not { } blocks)
        {
            return [];
        }

        // PropertyValidationService.ValidatePropertyValue has the same condition.
        bool JudgeInvariant() =>
            contentSettings.Value.AllowEditInvariantFromNonDefault
            || context.CulturesBeingValidated.InvariantContains(this.defaultLanguage.Value);

        List<BlockFinding> findings = [];
        HashSet<string> reported = [.. skip];
        foreach (VisitedBlock block in Visit(blocks, blocks.Layout, context))
        {
            findings.AddRange(this.Judge(block, context, JudgeInvariant).Where(finding => reported.Add(finding.JsonPath)));
        }

        return findings;
    }

    /// <summary>
    /// Answers whether there is an empty property in the blocks of a value, at any depth, that a rule makes mandatory.
    /// </summary>
    /// <param name="propertyEditorAlias">The alias of the property editor.</param>
    /// <param name="value">The value.</param>
    /// <param name="context">The context Umbraco validates the value in.</param>
    /// <param name="judgeInvariant">
    /// Whether the values without a language count. They do not when the value is shared by all languages and only another
    /// language than the default one is published: Umbraco then keeps the published ones.
    /// </param>
    /// <param name="hasLanguages">
    /// Whether what holds the value, the page or a block, varies by language. When it does not, a property that varies has
    /// one value in a block: the one the website shows. Inside a block, the element type of that block decides.
    /// </param>
    /// <returns>Whether there is one.</returns>
    public bool HasMissing(
        string propertyEditorAlias,
        object? value,
        PropertyValidationContext context,
        bool judgeInvariant = true,
        bool hasLanguages = true) =>
        this.HasMissing(propertyEditorAlias, value, context, judgeInvariant, hasLanguages, isWhole: false);

    // isWhole: the value is inside the value of one language, with which everything in it goes live.
    private bool HasMissing(
        string propertyEditorAlias,
        object? value,
        PropertyValidationContext context,
        bool judgeInvariant,
        bool hasLanguages,
        bool isWhole) =>
        this.Read(propertyEditorAlias, value) is { } blocks
        && Visit(blocks, blocks.References, context, hasLanguages ? null : this.CreateOneValue(context, isWhole)).Any(block =>
            this.Judge(block, context, () => judgeInvariant).Any()

            // Everything inside the value of one language is published with that language.
            || block.Item.Values.Where((nested, index) =>
                nested.PropertyType is { } propertyType
                && IsBlockEditor(propertyType.PropertyEditorAlias)
                && block.Has(propertyType)
                && block.IndexOf(nested.Alias) == index
                && block.GoesLive(nested.Alias, propertyType.VariesByCulture())
                && this.HasMissing(
                    propertyType.PropertyEditorAlias,
                    nested.Value,
                    context,
                    judgeInvariant || block.Culture is not null,
                    hasLanguages && this.Varies(block.Item.ContentTypeKey),
                    isWhole || block.Culture is not null)).Any());

    // The visits of BlockEditorValidatorBase: one per language that is validated and one for the values without a language,
    // each with its own numbering of the blocks that are exposed for it. With oneValue, for a value in a page or block
    // that does not vary by language, there is one visit.
    private static IEnumerable<VisitedBlock> Visit(
        BlockData blocks,
        IReadOnlyCollection<ContentAndSettingsReference> layout,
        PropertyValidationContext context,
        OneValue? oneValue = null)
    {
        // BlockEditorVarianceHandler.AlignedExposeVarianceAsync decides the same for the website.
        HashSet<Guid> shown = oneValue is null ? [] : ExposedFor(oneValue.IsFor);
        HashSet<Guid> withoutLanguage = oneValue is null ? [] : ExposedFor(culture => culture.IsNullOrWhiteSpace());

        foreach (string? culture in oneValue is null ? Cultures(blocks, context) : [null])
        {
            HashSet<Guid> content = [.. blocks.Expose.Where(e => culture is null || e.Culture == culture).Select(e => e.ContentKey)];
            HashSet<Guid> settings = [.. SettingsOf(content)];

            foreach (VisitedBlock block in Number("contentData", blocks.Content, content).Concat(Number("settingsData", blocks.Settings, settings)))
            {
                yield return block;
            }

            IEnumerable<VisitedBlock> Number(string group, IEnumerable<BlockItemData> items, HashSet<Guid> keys) =>
                items.Where(item => keys.Contains(item.Key))
                    .Select((item, index) => new VisitedBlock(
                        $"{blocks.PathPrefix}{group}[{index}]",
                        item,
                        culture,
                        shown.Contains(item.Key) ? oneValue : null,
                        withoutLanguage.Contains(item.Key)));
        }

        IEnumerable<Guid> SettingsOf(HashSet<Guid> content) =>
            layout.Where(l => l.SettingsKey.HasValue && content.Contains(l.ContentKey)).Select(l => l.SettingsKey!.Value);

        HashSet<Guid> ExposedFor(Func<string?, bool> matches)
        {
            HashSet<Guid> content = [.. blocks.Expose.Where(e => matches(e.Culture)).Select(e => e.ContentKey)];
            return [.. content, .. SettingsOf(content)];
        }
    }

    private static IEnumerable<string?> Cultures(BlockData blocks, PropertyValidationContext context)
    {
        bool all = context.Culture == "*";
        string? own = all ? null : context.Culture.NullOrWhiteSpaceAsNull();
        IEnumerable<string?> others = all ? blocks.Expose.Select(e => e.Culture).WhereNotNull() : context.CulturesBeingValidated;
        if (own is not null)
        {
            others = [null];
        }

        return others.Prepend(own).Distinct();
    }

    private static object? ReadValue(VisitedBlock block, string alias, string? culture) =>
        (block.IndexOf(alias, culture) is var index and >= 0 ? block.Item.Values[index].Value : null) switch
        {
            // The conditions know JSON as an element.
            JsonNode node => JsonSerializer.SerializeToElement(node),
            var value => value,
        };

    private IEnumerable<BlockFinding> Judge(VisitedBlock block, PropertyValidationContext context, Func<bool> judgeInvariant)
    {
        foreach ((IPropertyType propertyType, EffectivePropertyRules propertyRules) in this.JudgedProperties(block.Item.ContentTypeKey))
        {
            if (!block.Has(propertyType)
                || !block.GoesLive(propertyType.Alias, propertyType.VariesByCulture())
                || !(propertyRules.MandatoryWhen ?? []).Concat(propertyRules.ShowWhen ?? [])
                    .All(condition => block.GoesLive(condition.TriggerAlias, condition.TriggerVariesByCulture))
                || !ConditionalMandatory.IsMandatory(propertyRules, block.Culture, (alias, culture) => ReadValue(block, alias, culture))
                || (block.Culture is null && !valueCheck.MergesLanguages(propertyType) && !judgeInvariant()))
            {
                continue;
            }

            int index = block.IndexOf(propertyType.Alias);
            IReadOnlyList<ValidationResult> results =
                valueCheck.Missing(propertyType, index < 0 ? null : block.Item.Values[index].Value, context);
            if (results.Count > 0)
            {
                string entry = index < 0
                    ? JsonPathExpression.MissingPropertyValue(propertyType.Alias, block.Culture, null)
                    : index.ToString(CultureInfo.InvariantCulture);
                yield return new BlockFinding($"{block.Path}.values[{entry}].value", results);
            }
        }
    }

    // Umbraco merges a value that the languages share per language, and leaves the values of the others as they are
    // (BlockValuePropertyValueEditorBase.MergePartialPropertyValueForCulture). Without languages to validate, or inside the
    // value of one language, the whole value goes live.
    private OneValue CreateOneValue(PropertyValidationContext context, bool isWhole)
    {
        bool defaultGoesLive = isWhole
            || !context.Culture.IsNullOrWhiteSpace()
            || !context.CulturesBeingValidated.Any()
            || context.CulturesBeingValidated.InvariantContains(this.defaultLanguage.Value);
        return new OneValue(this.defaultLanguage.Value, defaultGoesLive);
    }

    private bool Varies(Guid elementTypeKey)
    {
        if (!this.varying.TryGetValue(elementTypeKey, out bool varies))
        {
            varies = elementTypes.GetMany([elementTypeKey]).Any(type => type.VariesByCulture());
            this.varying[elementTypeKey] = varies;
        }

        return varies;
    }

    // The properties of an element type that have a rule. Reading the composed properties copies them, so once per type.
    private (IPropertyType PropertyType, EffectivePropertyRules Rules)[] JudgedProperties(Guid elementTypeKey)
    {
        if (!this.judged.TryGetValue(elementTypeKey, out (IPropertyType PropertyType, EffectivePropertyRules Rules)[]? found))
        {
            IReadOnlyDictionary<Guid, EffectivePropertyRules> typeRules = rules.Get(elementTypeKey);
            found = typeRules.Count == 0
                ? []
                :
                [
                    .. elementTypes.GetMany([elementTypeKey])
                        .SelectMany(type => type.CompositionPropertyTypes)
                        .Where(property => typeRules.ContainsKey(property.Key))
                        .Select(property => (property, typeRules[property.Key])),
                ];
            this.judged[elementTypeKey] = found;
        }

        return found;
    }

    private BlockData? Read(string propertyEditorAlias, object? value)
    {
        if (propertyEditorAlias.InvariantEquals(Constants.PropertyEditors.Aliases.BlockList))
        {
            return this.Parse(new BlockListEditorDataConverter(serializer), value);
        }

        if (propertyEditorAlias.InvariantEquals(Constants.PropertyEditors.Aliases.BlockGrid))
        {
            return this.Parse(new BlockGridEditorDataConverter(serializer), value);
        }

        if (propertyEditorAlias.InvariantEquals(Constants.PropertyEditors.Aliases.SingleBlock))
        {
            return this.Parse(new SingleBlockEditorDataConverter(serializer), value);
        }

        return propertyEditorAlias.InvariantEquals(Constants.PropertyEditors.Aliases.RichText)
            && RichTextPropertyEditorHelper.TryParseRichTextEditorValue(value, serializer, NullLogger.Instance, out RichTextEditorValue? text)
            && text.Blocks is not null
                ? this.Clean(new RichTextEditorBlockDataConverter(serializer), text.Blocks, "blocks.")
                : null;
    }

    private BlockData? Parse<TValue, TLayout>(BlockEditorDataConverter<TValue, TLayout> converter, object? value)
        where TValue : BlockValue<TLayout>, new()
        where TLayout : class, IBlockLayoutItem, new() =>
        value?.ToString() is { } json
        && !string.IsNullOrWhiteSpace(json)
        && converter.TryDeserialize(json, out BlockEditorData<TValue, TLayout>? data)
            ? this.Clean(converter, data.BlockValue, string.Empty)
            : null;

    // Umbraco's own clean-up, as before its validation: only the blocks in the layout whose element type exists stay. It
    // logs what it removes, and has done so already for this value.
    private BlockData? Clean<TValue, TLayout>(BlockEditorDataConverter<TValue, TLayout> converter, TValue value, string pathPrefix)
        where TValue : BlockValue<TLayout>, new()
        where TLayout : class, IBlockLayoutItem, new() =>
        new BlockEditorValues<TValue, TLayout>(converter, elementTypes, NullLogger.Instance).ConvertAndClean(value) is { Layout: { } layout } data
            ? new BlockData(
                pathPrefix,
                data.BlockValue.ContentData,
                data.BlockValue.SettingsData,
                data.BlockValue.Expose,
                [.. layout.Select(item => new ContentAndSettingsReference(item.ContentKey, item.SettingsKey))],
                data.References)
            : null;

    // Layout is the top level only, which is where Umbraco's validation looks for settings; References has the blocks in
    // the areas of a block grid too.
    private sealed record BlockData(
        string PathPrefix,
        List<BlockItemData> Content,
        List<BlockItemData> Settings,
        IList<BlockItemVariation> Expose,
        IReadOnlyCollection<ContentAndSettingsReference> Layout,
        IReadOnlyCollection<ContentAndSettingsReference> References);

    // Inside a page or block that does not vary by language, a varying property has one value on the website: the one
    // without a language or in the default language.
    private sealed record OneValue(string DefaultLanguage, bool DefaultGoesLive)
    {
        public bool IsFor(string? culture) => culture.IsNullOrWhiteSpace() || culture.InvariantEquals(this.DefaultLanguage);
    }

    // OneValue is set only when the website shows the block.
    private sealed record VisitedBlock(string Path, BlockItemData Item, string? Culture, OneValue? OneValue, bool ExposedWithoutLanguage)
    {
        // Whether the property has a value in this visit.
        public bool Has(IPropertyType propertyType) =>
            this.OneValue is not null || propertyType.VariesByCulture() == (this.Culture is not null);

        public int IndexOf(string alias) => this.IndexOf(alias, this.Culture);

        // Whether this publish makes the value, or its absence, live. Umbraco's own visit per language judges the rest.
        public bool GoesLive(string alias, bool varies)
        {
            if (this.OneValue is null or { DefaultGoesLive: true })
            {
                return true;
            }

            // A value that is not there belongs to the default language when the block or the property has languages.
            return this.IndexOf(alias) is var index and >= 0
                ? this.Item.Values[index].Culture.IsNullOrWhiteSpace()
                : !varies || (this.ExposedWithoutLanguage && !this.Item.Values.Any(value => IsFor(value, alias)));
        }

        // With one value, the last one counts (BlockEditorVarianceHandler.AlignedPropertyVarianceAsync, BlockEditorConverter.ConvertToElement).
        public int IndexOf(string alias, string? culture) => this.OneValue is { } one
            ? this.Item.Values.ToList().FindLastIndex(value => IsFor(value, alias) && one.IsFor(value.Culture))
            : this.Item.Values.FindIndex(value => IsFor(value, alias) && value.Culture.InvariantEquals(culture));

        private static bool IsFor(BlockPropertyValue value, string alias) =>
            value.Alias.InvariantEquals(alias) && value.Segment.IsNullOrWhiteSpace();
    }
}
