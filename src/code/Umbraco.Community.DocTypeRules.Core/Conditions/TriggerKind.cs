// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// What sort of value a trigger property holds, which decides how it can be compared.
/// </summary>
/// <remarks>
/// Each name is set twice, for the reason given on <see cref="Rules.CreationMode"/>.
/// </remarks>
internal enum TriggerKind
{
    /// <summary>
    /// A toggle.
    /// </summary>
    [EnumMember(Value = "boolean")]
    [JsonStringEnumMemberName("boolean")]
    Boolean,

    /// <summary>
    /// A piece of text, a chosen radio button included.
    /// </summary>
    [EnumMember(Value = "text")]
    [JsonStringEnumMemberName("text")]
    Text,

    /// <summary>
    /// A number.
    /// </summary>
    [EnumMember(Value = "number")]
    [JsonStringEnumMemberName("number")]
    Number,

    /// <summary>
    /// A list of chosen options or tags.
    /// </summary>
    [EnumMember(Value = "list")]
    [JsonStringEnumMemberName("list")]
    List,

    /// <summary>
    /// Anything else; only whether it is empty can be asked.
    /// </summary>
    [EnumMember(Value = "other")]
    [JsonStringEnumMemberName("other")]
    Other,
}
