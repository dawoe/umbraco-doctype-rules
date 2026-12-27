// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Reads and writes a <see cref="CreationMode"/> as its name only; a number is not a mode. It is set on the properties,
/// as a converter there wins over the string enum converter of Umbraco's JSON options, which takes numbers.
/// </summary>
internal sealed class CreationModeConverter : JsonStringEnumConverter<CreationMode>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CreationModeConverter"/> class.
    /// </summary>
    public CreationModeConverter()
        : base(namingPolicy: null, allowIntegerValues: false)
    {
    }
}
