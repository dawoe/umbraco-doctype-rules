// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// The default <see cref="IDocTypeRulesService"/>.
/// </summary>
/// <param name="contentTypeService">Umbraco's document types.</param>
/// <param name="store">The stored rules.</param>
internal sealed class DocTypeRulesService(IContentTypeService contentTypeService, IDocTypeRulesStore store) : IDocTypeRulesService
{
    /// <inheritdoc />
    public async Task<(DocTypeRuleSet Rules, IReadOnlyList<RuleWarning> Warnings)?> GetAsync(Guid documentTypeKey, CancellationToken ct)
    {
        if (contentTypeService.Get(documentTypeKey) is null)
        {
            return null;
        }

        DocTypeRuleSet rules = await store.GetAsync(documentTypeKey, ct) ?? new DocTypeRuleSet();
        return (rules, []);
    }

    /// <inheritdoc />
    public async Task<SaveRulesResult> SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rules);

        IContentType? contentType = contentTypeService.Get(documentTypeKey);
        if (contentType is null)
        {
            return new SaveRulesResult(SaveRulesStatus.DocumentTypeNotFound, [], []);
        }

        List<string> errors = Validate(contentType, rules);
        if (errors.Count > 0)
        {
            return new SaveRulesResult(SaveRulesStatus.Invalid, errors, []);
        }

        rules.SchemaVersion = DocTypeRuleSet.CurrentSchemaVersion;
        await store.SaveAsync(documentTypeKey, rules, ct);
        return new SaveRulesResult(SaveRulesStatus.Saved, [], []);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EffectiveRules>> GetEffectiveAsync(
        IReadOnlyCollection<Guid> documentTypeKeys,
        IReadOnlyCollection<string> userGroupAliases,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documentTypeKeys);

        Guid[] keys = [.. documentTypeKeys.Distinct()];

        // Umbraco returns every document type for an empty list of keys.
        if (documentTypeKeys.Count == 0)
        {
            return [];
        }

        Dictionary<Guid, IContentType> contentTypes = contentTypeService.GetMany(keys).ToDictionary(t => t.Key);
        var sources = contentTypes.Values.ToDictionary(t => t.Key, t => t.CompositionKeys().Append(t.Key).ToArray());
        IReadOnlyDictionary<Guid, DocTypeRuleSet> stored =
            await store.GetManyAsync([.. sources.Values.SelectMany(source => source).Distinct()], ct);

        return [.. keys.Where(contentTypes.ContainsKey).Select(key => Merge(key, sources[key], stored))];
    }

    private static List<string> Validate(IContentType contentType, DocTypeRuleSet rules)
    {
        HashSet<Guid> properties = [.. contentType.PropertyTypes.Select(p => p.Key)];
        HashSet<Guid> containers = [.. contentType.PropertyGroups.Select(g => g.Key)];

        List<string> errors =
        [
            .. rules.Properties.Keys
                .Where(key => !properties.Contains(key))
                .Select(key => $"The property {key} is not a property of this document type."),
            .. rules.Containers.Keys
                .Where(key => !containers.Contains(key))
                .Select(key => $"The container {key} is not a tab or group of this document type."),
        ];

        if (contentType.IsElement && !rules.Document.IsEmpty)
        {
            errors.Add("An element type cannot have document rules.");
        }

        return errors;
    }

    // The type itself is the last source, so its own sections win.
    private static EffectiveRules Merge(Guid documentTypeKey, Guid[] sources, IReadOnlyDictionary<Guid, DocTypeRuleSet> stored)
    {
        var properties = new Dictionary<Guid, PropertyRules>();
        foreach (Guid source in sources)
        {
            if (stored.TryGetValue(source, out DocTypeRuleSet? rules))
            {
                foreach ((Guid propertyKey, PropertyRules section) in rules.Properties)
                {
                    properties[propertyKey] = section;
                }
            }
        }

        DocTypeRuleSet own = stored.GetValueOrDefault(documentTypeKey) ?? new DocTypeRuleSet();
        return new EffectiveRules(documentTypeKey, own.Document, properties, own.Containers);
    }
}
