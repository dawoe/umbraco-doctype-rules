// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// How the value of a trigger property is compared.
/// </summary>
/// <remarks>
/// Each name is set twice, for the reason given on <see cref="CreationMode"/>.
/// </remarks>
internal enum ConditionComparison
{
    /// <summary>
    /// The value is the given value. For a toggle: it is on, or off.
    /// </summary>
    [EnumMember(Value = "equals")]
    [JsonStringEnumMemberName("equals")]
    Equals,

    /// <summary>
    /// The value is not the given value.
    /// </summary>
    [EnumMember(Value = "notEquals")]
    [JsonStringEnumMemberName("notEquals")]
    NotEquals,

    /// <summary>
    /// The given option is one of the chosen options.
    /// </summary>
    [EnumMember(Value = "contains")]
    [JsonStringEnumMemberName("contains")]
    Contains,

    /// <summary>
    /// The given option is not one of the chosen options.
    /// </summary>
    [EnumMember(Value = "notContains")]
    [JsonStringEnumMemberName("notContains")]
    NotContains,

    /// <summary>
    /// There is no value.
    /// </summary>
    [EnumMember(Value = "isEmpty")]
    [JsonStringEnumMemberName("isEmpty")]
    IsEmpty,

    /// <summary>
    /// There is a value.
    /// </summary>
    [EnumMember(Value = "isNotEmpty")]
    [JsonStringEnumMemberName("isNotEmpty")]
    IsNotEmpty,
}
