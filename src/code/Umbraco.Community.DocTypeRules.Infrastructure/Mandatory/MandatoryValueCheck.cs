// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Asks Umbraco whether a value is empty for a property, as it would for a property that is always mandatory.
/// </summary>
/// <param name="inner">Umbraco's validation.</param>
/// <param name="editors">The property editors.</param>
/// <param name="dataTypes">The data types.</param>
internal sealed class MandatoryValueCheck(
    IPropertyValidationService inner,
    PropertyEditorCollection editors,
    IDataTypeService dataTypes)
{
    /// <summary>
    /// Validates a value as if the property is mandatory and leaves out what is wrong with it anyway, so that any result
    /// means that it is empty.
    /// </summary>
    /// <param name="propertyType">The property.</param>
    /// <param name="value">The value.</param>
    /// <param name="context">The context Umbraco validates the value in.</param>
    /// <returns>
    /// Umbraco's results about the empty value. None when there is a value, and none when the property editor or the data
    /// type is missing, because nobody can fill in the property then.
    /// </returns>
    public IReadOnlyList<ValidationResult> Missing(IPropertyType propertyType, object? value, PropertyValidationContext context)
    {
        if (editors[propertyType.PropertyEditorAlias] is not { } editor
            || dataTypes.GetAsync(propertyType.DataTypeKey).GetAwaiter().GetResult() is not { } dataType)
        {
            return [];
        }

        ValidationResult[] required = Validate(isRequired: true);

        // The value can have other problems, which are not ours to report: Umbraco does not validate every value it is
        // asked for here. Umbraco adds the result about an empty value after the others.
        return required.Length == 0 ? [] : required[Math.Min(Validate(isRequired: false).Length, required.Length)..];

        ValidationResult[] Validate(bool isRequired) =>
        [
            .. inner.ValidatePropertyValue(
                editor,
                dataType,
                value,
                isRequired,
                validationRegExp: null,
                propertyType.MandatoryMessage,
                validationRegExpMessage: null,
                context),
        ];
    }

    /// <summary>
    /// Answers whether the editor merges the value of an invariant property per language, as the block editors do.
    /// Umbraco validates such a property with every language.
    /// </summary>
    /// <param name="propertyType">The property.</param>
    /// <returns>Whether the editor merges; false when it is missing.</returns>
    public bool MergesLanguages(IPropertyType propertyType) =>
        editors[propertyType.PropertyEditorAlias]?.CanMergePartialPropertyValues(propertyType) is true;
}
