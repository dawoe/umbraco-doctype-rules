// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Turns stored rules of a feature into what applies to the current user. Contributors are registered as singletons and
/// run in registration order.
/// </summary>
internal interface IEffectiveRulesContributor
{
    /// <summary>
    /// Changes the property and container rules of <paramref name="effective"/>. A property or container without rules
    /// has no entry; add one when it needs it. The document rules are the stored ones and must not be changed.
    /// </summary>
    /// <param name="effective">The effective rules so far.</param>
    /// <param name="context">The document type, the user and the stored rules.</param>
    void Apply(EffectiveRules effective, EffectiveRulesContext context);
}
