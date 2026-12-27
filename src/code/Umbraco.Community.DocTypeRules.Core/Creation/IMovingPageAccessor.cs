// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Creation;

/// <summary>
/// Answers which page is being moved right now, so that it can be left out when pages are counted.
/// </summary>
internal interface IMovingPageAccessor
{
    /// <summary>
    /// Gets the key of the page the current request is moving; null when it moves none or there is no request.
    /// </summary>
    Guid? MovingPageKey { get; }
}
