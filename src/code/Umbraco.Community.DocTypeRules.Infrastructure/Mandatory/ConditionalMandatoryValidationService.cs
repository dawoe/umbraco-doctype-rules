// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Umbraco's property validation, which every publish goes through, with the "mandatory when" rules added: a page is not
/// valid while a property is empty that a rule makes mandatory.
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
        PropertyValidationContext validationContext) =>
        this.inner.ValidatePropertyValue(propertyType, postedValue, validationContext);

    private IProperty[] FindMissing(IContent content, IProperty[] alreadyInvalid, CultureImpact impact)
    {
        IReadOnlyDictionary<Guid, EffectivePropertyRules> found = this.rules.Value.Get(content.ContentType.Key);
        if (found.Count == 0)
        {
            return [];
        }

        return
        [
            .. content.Properties.Where(property =>
                found.TryGetValue(property.PropertyType.Key, out EffectivePropertyRules? propertyRules)
                && !alreadyInvalid.Contains(property)
                && this.IsMissing(content, property, propertyRules, impact)),
        ];
    }

    private bool IsMissing(IContent content, IProperty property, EffectivePropertyRules propertyRules, CultureImpact impact)
    {
        // Every condition of a property carries the same answer.
        bool varies = propertyRules.MandatoryWhen is [{ VariesByCulture: true }, ..];
        return this.ValuesToJudge(content, property.PropertyType, varies, impact).Any(judged =>
            ConditionalMandatory.IsMandatory(propertyRules, judged.Culture, (alias, culture) => content.GetValue(alias, culture, null, false))
            && this.valueCheck.Value.Missing(property.PropertyType, property.GetValue(judged.Culture, null, false), judged.Context).Count > 0);
    }

    // The values that Umbraco's IsPropertyDataValid looks at for the impact, each with the context it uses, and the
    // invariant values whenever the default language is published.
    private IEnumerable<(string? Culture, PropertyValidationContext Context)> ValuesToJudge(
        IContent content,
        IPropertyType propertyType,
        bool varies,
        CultureImpact impact)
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

        return impact.ImpactsAlsoInvariantProperties || !content.Published || this.IsDefaultLanguage(impact.Culture)
            ? [(null, PropertyValidationContext.Empty())]
            : [];
    }

    // Umbraco's publish of a page passes "is mandatory" for "is default" (ContentService.StrategyCanPublish), so the impact
    // does not tell. The invariant values do go live with the default language.
    private bool IsDefaultLanguage(string? culture) =>
        this.services.GetRequiredService<ILanguageService>().GetDefaultIsoCodeAsync().GetAwaiter().GetResult().InvariantEquals(culture);

    private ConditionalMandatoryRules CreateRules() => new(
        new Lazy<IDocTypeRulesService>(this.services.GetRequiredService<IDocTypeRulesService>, LazyThreadSafetyMode.PublicationOnly),
        this.services.GetRequiredService<IDocTypeRulesStore>(),
        this.services.GetRequiredService<DocTypeRulesCache>(),
        this.services.GetRequiredService<IRuntimeState>(),
        this.services.GetRequiredService<RulesStartupState>(),
        this.services.GetRequiredService<ILogger<ConditionalMandatoryRules>>());

    private MandatoryValueCheck CreateValueCheck() => new(
        this.inner,
        this.services.GetRequiredService<PropertyEditorCollection>(),
        this.services.GetRequiredService<IDataTypeService>());
}
