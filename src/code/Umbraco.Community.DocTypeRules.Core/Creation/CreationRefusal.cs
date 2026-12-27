// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Creation;

/// <summary>
/// Whether a new page is refused, and by which mode.
/// </summary>
internal enum CreationRefusal
{
    /// <summary>
    /// The page is allowed.
    /// </summary>
    None,

    /// <summary>
    /// The one page allowed in the CMS exists.
    /// </summary>
    OnceInCms,

    /// <summary>
    /// The one page allowed under the parent exists.
    /// </summary>
    OnceUnderParent,

    /// <summary>
    /// The one page allowed below the boundary page exists.
    /// </summary>
    OnceUnderAncestor,
}
