// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Reads and writes a <see cref="TriggerKind"/> as its name only; a number is not a kind.
/// </summary>
internal sealed class TriggerKindConverter : JsonStringEnumConverter<TriggerKind>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TriggerKindConverter"/> class.
    /// </summary>
    public TriggerKindConverter()
        : base(namingPolicy: null, allowIntegerValues: false)
    {
    }
}
