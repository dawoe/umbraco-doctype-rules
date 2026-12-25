// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Announces committed rule changes, so every server drops what it cached for the document type.
/// </summary>
internal interface IRulesChangeNotifier
{
    /// <summary>
    /// Announces that the rules of a document type changed.
    /// </summary>
    /// <param name="documentTypeKey">The key of the document type.</param>
    void Notify(Guid documentTypeKey);
}
