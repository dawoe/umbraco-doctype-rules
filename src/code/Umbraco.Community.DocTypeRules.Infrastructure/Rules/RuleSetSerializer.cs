// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Converts a <see cref="DocTypeRuleSet"/> to and from the stored JSON.
/// </summary>
/// <param name="logger">The logger.</param>
internal sealed class RuleSetSerializer(ILogger<RuleSetSerializer> logger)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// Serializes a set.
    /// </summary>
    /// <param name="rules">The set.</param>
    /// <returns>The JSON.</returns>
    public string Serialize(DocTypeRuleSet rules) => JsonSerializer.Serialize(rules, Options);

    /// <summary>
    /// Deserializes a stored value.
    /// </summary>
    /// <param name="json">The stored value.</param>
    /// <param name="rules">The set, or null when the value cannot be read.</param>
    /// <param name="error">Why the value cannot be read, when that is known.</param>
    /// <returns>Whether the value can be read.</returns>
    public bool TryDeserialize(string json, [NotNullWhen(true)] out DocTypeRuleSet? rules, out Exception? error)
    {
        error = null;
        try
        {
            rules = JsonSerializer.Deserialize<DocTypeRuleSet>(json, Options);
        }
        catch (JsonException ex)
        {
            error = ex;
            rules = null;
        }

        if (rules is null)
        {
            return false;
        }

        RemoveNullEntries(rules.Properties);
        RemoveNullEntries(rules.Containers);
        return true;
    }

    /// <summary>
    /// Deserializes a stored value. A value that cannot be read is logged and gives an empty set.
    /// </summary>
    /// <param name="json">The stored value.</param>
    /// <param name="documentTypeKey">The document type the value belongs to, for the log.</param>
    /// <returns>The set.</returns>
    public DocTypeRuleSet Deserialize(string json, Guid documentTypeKey)
    {
        if (this.TryDeserialize(json, out DocTypeRuleSet? rules, out Exception? error))
        {
            return rules;
        }

        logger.LogWarning(error, "Doctype Rules: the stored rules of document type {DocumentTypeKey} cannot be read and are taken as empty.", documentTypeKey);
        return new DocTypeRuleSet();
    }

    private static void RemoveNullEntries<TSection>(Dictionary<Guid, TSection> sections)
    {
        foreach (Guid key in sections.Where(pair => pair.Value is null).Select(pair => pair.Key).ToList())
        {
            sections.Remove(key);
        }
    }
}
