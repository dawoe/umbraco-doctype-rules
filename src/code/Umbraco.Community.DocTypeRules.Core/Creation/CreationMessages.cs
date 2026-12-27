// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Creation;

/// <summary>
/// The texts of the refusals. English only.
/// </summary>
internal static class CreationMessages
{
    /// <summary>
    /// The message of a refusal.
    /// </summary>
    /// <param name="refusal">The reason of the refusal.</param>
    /// <param name="documentTypeName">The name of the document type of the refused page.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page is not refused.</exception>
    public static string For(CreationRefusal refusal, string documentTypeName) => refusal switch
    {
        CreationRefusal.OnceInCms =>
            $"A page of type \"{documentTypeName}\" already exists. Only one is allowed in the CMS.",
        CreationRefusal.OnceUnderParent =>
            $"A page of type \"{documentTypeName}\" already exists here. Only one is allowed under the same parent.",
        CreationRefusal.OnceUnderAncestor =>
            $"A page of type \"{documentTypeName}\" already exists in this part of the site. Only one is allowed there.",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "An allowed page has no message."),
    };
}
