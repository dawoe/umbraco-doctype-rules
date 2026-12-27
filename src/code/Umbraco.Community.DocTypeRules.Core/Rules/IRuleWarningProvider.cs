// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Finds the rules of a feature that are accepted but probably not intended. Providers are registered as singletons;
/// their warnings are returned in registration order.
/// </summary>
internal interface IRuleWarningProvider
{
    /// <summary>
    /// Gets the warnings about the rules stored on a document type. A provider that throws is logged and all its
    /// warnings are left out, also those it gave before it failed. One save can ask it twice.
    /// </summary>
    /// <param name="rules">The stored rules. The request returns them, so they must not be changed.</param>
    /// <param name="contentType">The document type.</param>
    /// <returns>The warnings.</returns>
    IEnumerable<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType);
}
