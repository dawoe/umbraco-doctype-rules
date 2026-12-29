// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// The ways a page can be published in Umbraco.
/// </summary>
internal enum PublishPath
{
    /// <summary>
    /// The service behind the backoffice's publish button.
    /// </summary>
    Backoffice,

    /// <summary>
    /// The service that code uses.
    /// </summary>
    Code,

    /// <summary>
    /// Publish with descendants.
    /// </summary>
    Branch,

    /// <summary>
    /// A release date.
    /// </summary>
    Schedule,
}
