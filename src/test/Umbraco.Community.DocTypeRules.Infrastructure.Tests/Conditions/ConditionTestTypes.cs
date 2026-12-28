// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Strings;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions;

/// <summary>
/// Builds document types for the tests of conditions.
/// </summary>
internal static class ConditionTestTypes
{
    private static readonly DefaultShortStringHelper ShortStringHelper = new(Options.Create(new RequestHandlerSettings()));

    /// <summary>
    /// Builds a document type.
    /// </summary>
    /// <param name="alias">The alias and name.</param>
    /// <param name="variations">What varies.</param>
    /// <returns>The type.</returns>
    public static ContentType Type(string alias, ContentVariation variations = ContentVariation.Nothing) =>
        new(ShortStringHelper, -1) { Alias = alias, Name = alias, Key = Guid.NewGuid(), Variations = variations };

    /// <summary>
    /// Adds a property to a document type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="alias">The alias and name.</param>
    /// <param name="editor">The property editor.</param>
    /// <param name="variations">What varies.</param>
    /// <returns>The property.</returns>
    public static PropertyType Add(
        ContentType type,
        string alias,
        string editor = "Umbraco.TextBox",
        ContentVariation variations = ContentVariation.Nothing)
    {
        var property = new PropertyType(ShortStringHelper, editor, ValueStorageType.Nvarchar)
        {
            Alias = alias,
            Name = alias,
            Key = Guid.NewGuid(),
            Variations = variations,
        };
        Assert.That(type.AddPropertyType(property, "content", "Content"), Is.True);
        return property;
    }
}
