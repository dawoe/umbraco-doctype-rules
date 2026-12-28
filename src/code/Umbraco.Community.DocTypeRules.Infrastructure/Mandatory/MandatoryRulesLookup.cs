// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// The rules during one validation call. A page can hold many blocks of the same element type, so each type is read once,
/// and after a failure nothing is read any more, so that it is logged once. Not for use by several threads.
/// </summary>
/// <param name="rules">Reads the rules.</param>
internal sealed class MandatoryRulesLookup(ConditionalMandatoryRules rules)
{
    private readonly Dictionary<Guid, IReadOnlyDictionary<Guid, EffectivePropertyRules>> read = [];

    /// <summary>
    /// Gets a value indicating whether rules could not be read during this call.
    /// </summary>
    public bool HasFailed { get; private set; }

    /// <summary>
    /// Gets the effective rules of the properties of a document type that a rule can make mandatory.
    /// </summary>
    /// <param name="contentTypeKey">The key of the document type or element type.</param>
    /// <returns>The rules by property type key; empty once rules could not be read.</returns>
    public IReadOnlyDictionary<Guid, EffectivePropertyRules> Get(Guid contentTypeKey)
    {
        if (this.HasFailed)
        {
            return FrozenDictionary<Guid, EffectivePropertyRules>.Empty;
        }

        if (!this.read.TryGetValue(contentTypeKey, out IReadOnlyDictionary<Guid, EffectivePropertyRules>? found))
        {
            this.HasFailed = !rules.TryGet(contentTypeKey, out found);
            this.read[contentTypeKey] = found;
        }

        return found;
    }
}
