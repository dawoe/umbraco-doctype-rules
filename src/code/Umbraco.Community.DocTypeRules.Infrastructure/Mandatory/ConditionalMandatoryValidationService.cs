// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Cache.PropertyEditors;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.Validation;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Umbraco's property validation, which every publish goes through, with the "mandatory when" rules added: a page is not
/// valid while a property is empty that a rule makes mandatory, on the page itself or in a block.
/// </summary>
internal sealed class ConditionalMandatoryValidationService : IPropertyValidationService
{
    private readonly IPropertyValidationService inner;
    private readonly IServiceProvider services;
    private readonly Lazy<ConditionalMandatoryRules> rules;
    private readonly Lazy<MandatoryValueCheck> valueCheck;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConditionalMandatoryValidationService"/> class.
    /// </summary>
    /// <param name="inner">The validation to add the rules to.</param>
    /// <param name="services">
    /// The service provider. It is used at the first validation only: the rules service and the property editors depend on
    /// services that need this one.
    /// </param>
    public ConditionalMandatoryValidationService(IPropertyValidationService inner, IServiceProvider services)
    {
        this.inner = inner;
        this.services = services;

        // Publication only: the other modes keep an exception for as long as the site runs.
        this.rules = new Lazy<ConditionalMandatoryRules>(this.CreateRules, LazyThreadSafetyMode.PublicationOnly);
        this.valueCheck = new Lazy<MandatoryValueCheck>(this.CreateValueCheck, LazyThreadSafetyMode.PublicationOnly);
    }

    /// <inheritdoc />
    public bool IsPropertyDataValid(IContent content, out IProperty[] invalidProperties, CultureImpact? impact)
    {
        bool valid = this.inner.IsPropertyDataValid(content, out invalidProperties, impact);

        // Umbraco validates nothing without an impact.
        if (impact is null)
        {
            return valid;
        }

        try
        {
            IProperty[] missing = this.FindMissing(content, invalidProperties, impact);
            if (missing.Length == 0)
            {
                return valid;
            }

            invalidProperties = [.. invalidProperties, .. missing];
            return false;
        }
        catch (Exception ex)
        {
            this.services.GetRequiredService<ILogger<ConditionalMandatoryValidationService>>().LogError(
                ex,
                "Doctype Rules: checking \"mandatory when\" failed for document {DocumentKey}; Umbraco's own validation decides.",
                content.Key);
            return valid;
        }
    }

    /// <inheritdoc />
    public bool IsPropertyValid(IProperty property, PropertyValidationContext validationContext) =>
        this.inner.IsPropertyValid(property, validationContext);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> ValidatePropertyValue(
        IDataEditor editor,
        IDataType dataType,
        object? postedValue,
        bool isRequired,
        string? validationRegExp,
        string? isRequiredMessage,
        string? validationRegExpMessage,
        PropertyValidationContext validationContext) =>
        this.inner.ValidatePropertyValue(
            editor,
            dataType,
            postedValue,
            isRequired,
            validationRegExp,
            isRequiredMessage,
            validationRegExpMessage,
            validationContext);

    /// <inheritdoc />
    public IEnumerable<ValidationResult> ValidatePropertyValue(
        IPropertyType propertyType,
        object? postedValue,
        PropertyValidationContext validationContext)
    {
        IEnumerable<ValidationResult> found = this.inner.ValidatePropertyValue(propertyType, postedValue, validationContext);
        if (!BlockMandatoryWalker.IsBlockEditor(propertyType.PropertyEditorAlias))
        {
            return found;
        }

        // Outside the try: an exception of Umbraco's own validation is not ours to hide.
        ValidationResult[] results = [.. found];
        try
        {
            return this.FindInBlocks(propertyType, postedValue, validationContext, results) is { } missing
                ? [.. results, missing]
                : results;
        }
        catch (Exception ex)
        {
            this.services.GetRequiredService<ILogger<ConditionalMandatoryValidationService>>().LogError(
                ex,
                "Doctype Rules: checking \"mandatory when\" failed for the blocks in property {PropertyAlias} ({PropertyTypeKey}); Umbraco's own validation decides.",
                propertyType.Alias,
                propertyType.Key);
            return results;
        }
    }

    // The paths Umbraco's controller would add to its answer (JsonPathValidator is internal): those with a message.
    private static HashSet<string> ReportedPaths(IEnumerable<ValidationResult> results)
    {
        HashSet<string> paths = [];
        foreach (ValidationResult result in results)
        {
            Collect(result, string.Empty);
        }

        return paths;

        void Collect(ValidationResult result, string path)
        {
            if (result is not INestedValidationResults nested)
            {
                return;
            }

            if (result is IJsonPathValidationResult { JsonPath: var own })
            {
                path = path.Length == 0 ? own : $"{path}.{own}";
            }

            if (nested.ValidationResults.Any(child => !string.IsNullOrWhiteSpace(child.ErrorMessage)))
            {
                paths.Add(path);
            }

            foreach (ValidationResult child in nested.ValidationResults)
            {
                Collect(child, path);
            }
        }
    }

    // With an explicit language: whether the values without a language are judged with it. Umbraco's publish of a page passes
    // "is mandatory" for "is default" (ContentService.StrategyCanPublish), so the impact does not tell. The invariant values
    // do go live with the default language.
    private static bool JudgesInvariantValues(IContent content, CultureImpact impact, Lazy<string> defaultLanguage) =>
        impact.ImpactsAlsoInvariantProperties || !content.Published || defaultLanguage.Value.InvariantEquals(impact.Culture);

    private NestedValidationResults? FindInBlocks(
        IPropertyType propertyType,
        object? value,
        PropertyValidationContext context,
        ValidationResult[] results)
    {
        if (!this.rules.Value.IsAnyStored())
        {
            return null;
        }

        // Umbraco drops a message about the value itself, such as too many blocks, once there is a path beside it
        // (ContentValidationServiceBase.ValidateProperty). The value is refused already, so its message stays.
        HashSet<string> reported = ReportedPaths(results);
        if (results.Length > 0 && reported.Count == 0)
        {
            return null;
        }

        IReadOnlyList<BlockFinding> findings = this.CreateWalker(new MandatoryRulesLookup(this.rules.Value), this.ReadDefaultLanguageOnce())
            .Find(propertyType.PropertyEditorAlias, value, context, reported);
        if (findings.Count == 0)
        {
            return null;
        }

        var missing = new NestedValidationResults();
        foreach (BlockFinding finding in findings)
        {
            var atPath = new NestedJsonPathValidationResults(finding.JsonPath);
            foreach (ValidationResult result in finding.Results)
            {
                atPath.ValidationResults.Add(result);
            }

            missing.ValidationResults.Add(atPath);
        }

        return missing;
    }

    private IProperty[] FindMissing(IContent content, IProperty[] alreadyInvalid, CultureImpact impact)
    {
        if (!this.rules.Value.IsAnyStored())
        {
            return [];
        }

        var lookup = new MandatoryRulesLookup(this.rules.Value);
        IReadOnlyDictionary<Guid, EffectivePropertyRules> found = lookup.Get(content.ContentType.Key);
        Lazy<string> defaultLanguage = this.ReadDefaultLanguageOnce();
        var walker = new Lazy<BlockMandatoryWalker>(() => this.CreateWalker(lookup, defaultLanguage));

        List<IProperty> missing = [];
        List<string> failed = [];
        Exception? firstFailure = null;
        foreach (IProperty property in content.Properties.Where(property => !alreadyInvalid.Contains(property)))
        {
            // One value editor that throws must not let the other empty properties through.
            try
            {
                if (IsMissingAnywhere(property))
                {
                    missing.Add(property);
                }
            }
            catch (Exception ex)
            {
                firstFailure ??= ex;
                failed.Add(property.Alias);
            }
        }

        if (firstFailure is not null)
        {
            this.services.GetRequiredService<ILogger<ConditionalMandatoryValidationService>>().LogError(
                firstFailure,
                "Doctype Rules: checking \"mandatory when\" failed for properties {PropertyAliases} of document {DocumentKey}; Umbraco's own validation decides about them.",
                string.Join(", ", failed),
                content.Key);
        }

        return [.. missing];

        bool IsMissingAnywhere(IProperty property) =>
            (found.TryGetValue(property.PropertyType.Key, out EffectivePropertyRules? propertyRules)
                && this.IsMissing(content, property, propertyRules, impact, defaultLanguage))
            || (BlockMandatoryWalker.IsBlockEditor(property.PropertyType.PropertyEditorAlias)
                && !lookup.HasFailed
                && this.IsMissingInBlocks(content, property, walker.Value, impact, defaultLanguage));
    }

    private bool IsMissing(
        IContent content,
        IProperty property,
        EffectivePropertyRules propertyRules,
        CultureImpact impact,
        Lazy<string> defaultLanguage)
    {
        // Every condition of a property carries the same answer.
        bool varies = propertyRules.MandatoryWhen is [{ VariesByCulture: true }, ..];
        return this.ValuesToJudge(content, property.PropertyType, varies, impact, defaultLanguage).Any(judged =>
            ConditionalMandatory.IsMandatory(propertyRules, judged.Culture, (alias, culture) => content.GetValue(alias, culture, null, false))
            && this.valueCheck.Value.Missing(property.PropertyType, property.GetValue(judged.Culture, null, false), judged.Context).Count > 0);
    }

    private bool IsMissingInBlocks(
        IContent content,
        IProperty property,
        BlockMandatoryWalker walker,
        CultureImpact impact,
        Lazy<string> defaultLanguage)
    {
        IPropertyType propertyType = property.PropertyType;
        bool varies = propertyType.VariesByCulture();

        // Umbraco publishes a shared block value per language: the values in it without a language stay as they were,
        // unless the invariant values of the page go live too.
        bool judgeInvariant = varies || !impact.ImpactsExplicitCulture || JudgesInvariantValues(content, impact, defaultLanguage);
        return this.ValuesToJudge(content, propertyType, varies, impact, defaultLanguage).Any(judged =>
            walker.HasMissing(
                propertyType.PropertyEditorAlias,
                property.GetValue(judged.Culture, null, false),
                judged.Context,
                judgeInvariant,
                content.ContentType.VariesByCulture()));
    }

    // The values that Umbraco's IsPropertyDataValid looks at for the impact, each with the context it uses, and the
    // invariant values whenever the default language is published.
    private IEnumerable<(string? Culture, PropertyValidationContext Context)> ValuesToJudge(
        IContent content,
        IPropertyType propertyType,
        bool varies,
        CultureImpact impact,
        Lazy<string> defaultLanguage)
    {
        if (impact.ImpactsOnlyInvariantCulture)
        {
            return varies ? [] : [(null, PropertyValidationContext.Empty())];
        }

        if (impact.ImpactsAllCultures)
        {
            var all = PropertyValidationContext.CultureAndSegment("*", null);
            return varies ? content.AvailableCultures.Select(culture => ((string?)culture, all)) : [(null, all)];
        }

        if (varies)
        {
            return [(impact.Culture, PropertyValidationContext.CultureAndSegment(impact.Culture, null))];
        }

        if (this.valueCheck.Value.MergesLanguages(propertyType))
        {
            var merged = new PropertyValidationContext
            {
                Culture = null,
                Segment = null,
                CulturesBeingValidated = [impact.Culture!],
                SegmentsBeingValidated = [],
            };
            return [(null, merged)];
        }

        return JudgesInvariantValues(content, impact, defaultLanguage) ? [(null, PropertyValidationContext.Empty())] : [];
    }

    // One per validation call. Read when it is needed, as most calls do not.
    private Lazy<string> ReadDefaultLanguageOnce() =>
        new(() => this.services.GetRequiredService<ILanguageService>().GetDefaultIsoCodeAsync().GetAwaiter().GetResult());

    private ConditionalMandatoryRules CreateRules() => new(
        new Lazy<IDocTypeRulesService>(this.services.GetRequiredService<IDocTypeRulesService>, LazyThreadSafetyMode.PublicationOnly),
        this.services.GetRequiredService<IDocTypeRulesStore>(),
        this.services.GetRequiredService<DocTypeRulesCache>(),
        this.services.GetRequiredService<ContentTypeChanges>(),
        this.services.GetRequiredService<IRuntimeState>(),
        this.services.GetRequiredService<RulesStartupState>(),
        this.services.GetService<TimeProvider>() ?? TimeProvider.System,
        this.services.GetRequiredService<ILogger<ConditionalMandatoryRules>>());

    private BlockMandatoryWalker CreateWalker(MandatoryRulesLookup lookup, Lazy<string> defaultLanguage) => new(
        lookup,
        this.valueCheck.Value,
        this.services.GetRequiredService<IBlockEditorElementTypeCache>(),
        this.services.GetRequiredService<IJsonSerializer>(),
        defaultLanguage,
        this.services.GetRequiredService<IOptions<ContentSettings>>());

    private MandatoryValueCheck CreateValueCheck() => new(
        this.inner,
        this.services.GetRequiredService<PropertyEditorCollection>(),
        this.services.GetRequiredService<IDataTypeService>());
}
