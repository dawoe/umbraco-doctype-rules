// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Reads and writes a <see cref="ConditionComparison"/> as its name only; a number is not a comparison.
/// </summary>
internal sealed class ConditionComparisonConverter : JsonStringEnumConverter<ConditionComparison>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConditionComparisonConverter"/> class.
    /// </summary>
    public ConditionComparisonConverter()
        : base(namingPolicy: null, allowIntegerValues: false)
    {
    }
}
