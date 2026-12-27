// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// How often a page of a restricted document type may exist, and where.
/// </summary>
/// <remarks>
/// Each name is set twice: <see cref="JsonStringEnumMemberNameAttribute"/> for every string enum converter, and
/// <see cref="EnumMemberAttribute"/> for the OpenAPI document, where Umbraco's schema filter reads only that one.
/// </remarks>
internal enum CreationMode
{
    /// <summary>
    /// One page in the whole content tree.
    /// </summary>
    [EnumMember(Value = "onceInCms")]
    [JsonStringEnumMemberName("onceInCms")]
    OnceInCms,

    /// <summary>
    /// One page among the children of a parent, or among the root pages.
    /// </summary>
    [EnumMember(Value = "onceUnderParent")]
    [JsonStringEnumMemberName("onceUnderParent")]
    OnceUnderParent,

    /// <summary>
    /// One page below the nearest ancestor of a boundary document type.
    /// </summary>
    [EnumMember(Value = "onceUnderAncestor")]
    [JsonStringEnumMemberName("onceUnderAncestor")]
    OnceUnderAncestor,
}
