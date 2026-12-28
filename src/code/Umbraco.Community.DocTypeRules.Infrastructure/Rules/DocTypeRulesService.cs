// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Groups;
using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// The default <see cref="IDocTypeRulesService"/>.
/// </summary>
/// <param name="contentTypeService">Umbraco's document types.</param>
/// <param name="store">The stored rules.</param>
/// <param name="contributors">What the features add to the effective rules, in the order they run.</param>
/// <param name="warningProviders">What the features warn about, in the order the warnings are returned.</param>
/// <param name="logger">The logger.</param>
internal sealed class DocTypeRulesService(
    IContentTypeService contentTypeService,
    IDocTypeRulesStore store,
    IEnumerable<IEffectiveRulesContributor> contributors,
    IEnumerable<IRuleWarningProvider> warningProviders,
    ILogger<DocTypeRulesService> logger) : IDocTypeRulesService
{
    /// <inheritdoc />
    public async Task<(DocTypeRuleSet Rules, IReadOnlyList<RuleWarning> Warnings)?> GetAsync(Guid documentTypeKey, CancellationToken ct)
    {
        if (contentTypeService.Get(documentTypeKey) is not { } contentType)
        {
            return null;
        }

        DocTypeRuleSet rules = await store.GetAsync(documentTypeKey, ct) ?? new DocTypeRuleSet();
        return (rules, this.GetWarnings(rules, contentType));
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

        Normalize(rules);
        List<string> errors = this.Validate(contentType, rules);
        if (errors.Count > 0)
        {
            return new SaveRulesResult(SaveRulesStatus.Invalid, errors, []);
        }

        rules.SchemaVersion = DocTypeRuleSet.CurrentSchemaVersion;
        await store.SaveAsync(documentTypeKey, rules, ct);
        return new SaveRulesResult(SaveRulesStatus.Saved, [], this.GetWarnings(rules, contentType));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<EffectiveRules>> GetEffectiveAsync(
        IReadOnlyCollection<Guid> documentTypeKeys,
        IReadOnlyCollection<string> userGroupAliases,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documentTypeKeys);
        ArgumentNullException.ThrowIfNull(userGroupAliases);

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

        return [.. keys.Where(contentTypes.ContainsKey).Select(key => this.Merge(contentTypes[key], sources[key], stored, userGroupAliases))];
    }

    private static void Normalize(DocTypeRuleSet rules)
    {
        // A boundary type given twice counts once, and an empty list is the same as none.
        if (rules.Document.Creation is { BoundaryTypes: { } boundaryTypes } creation)
        {
            creation.BoundaryTypes = boundaryTypes.Count == 0 ? null : [.. boundaryTypes.Distinct()];
        }

        foreach (PropertyRules section in rules.Properties.Values)
        {
            section.Extra = EffectiveOnlyMembers.RemoveFrom(section.Extra);
            section.HideForGroups = GroupAliases.Normalize(section.HideForGroups);
            section.ReadOnlyForGroups = GroupAliases.Normalize(section.ReadOnlyForGroups);
        }

        foreach (ContainerRules section in rules.Containers.Values)
        {
            section.Extra = EffectiveOnlyMembers.RemoveFrom(section.Extra);
            section.HideForGroups = GroupAliases.Normalize(section.HideForGroups);
        }
    }

    // The type itself is the last source, so its own sections win.
    private static Dictionary<Guid, TSection> MergeSections<TSection>(
        Guid[] sources,
        IReadOnlyDictionary<Guid, DocTypeRuleSet> stored,
        Func<DocTypeRuleSet, Dictionary<Guid, TSection>> sections)
    {
        var merged = new Dictionary<Guid, TSection>();
        foreach (Guid source in sources)
        {
            if (stored.TryGetValue(source, out DocTypeRuleSet? rules))
            {
                foreach ((Guid key, TSection section) in sections(rules))
                {
                    merged[key] = section;
                }
            }
        }

        return merged;
    }

    private static IEnumerable<string> ValidateGroupAliases(DocTypeRuleSet rules)
    {
        static bool HasInvalid(List<string>? aliases) => aliases is not null && !aliases.TrueForAll(GroupAliases.IsValid);

        const string Problem = "names a user group alias that is empty, longer than 255 characters, or has white space at its start or end.";
        return
        [
            .. rules.Properties
                .Where(pair => HasInvalid(pair.Value.HideForGroups) || HasInvalid(pair.Value.ReadOnlyForGroups))
                .Select(pair => $"The property {pair.Key} {Problem}"),
            .. rules.Containers
                .Where(pair => HasInvalid(pair.Value.HideForGroups))
                .Select(pair => $"The tab or group {pair.Key} {Problem}"),
        ];
    }

    private List<RuleWarning> GetWarnings(DocTypeRuleSet rules, IContentType contentType)
    {
        List<RuleWarning> warnings = [];
        foreach (IRuleWarningProvider provider in warningProviders)
        {
            // A save has stored the rules already, so a failing provider must not fail the request.
            try
            {
                // Read to the end first: a provider can fail halfway, and then none of its warnings count.
                RuleWarning[] found = [.. provider.GetWarnings(rules, contentType)];
                warnings.AddRange(found);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Doctype Rules: {Provider} failed, so its warnings about the rules of document type {DocumentTypeKey} are missing.",
                    provider.GetType().Name,
                    contentType.Key);
            }
        }

        return warnings;
    }

    private List<string> Validate(IContentType contentType, DocTypeRuleSet rules)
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

        errors.AddRange(ValidateGroupAliases(rules));

        if (contentType.IsElement && !rules.Document.IsEmpty)
        {
            errors.Add("An element type cannot have document rules.");
        }

        if (rules.Document.Creation is { } creation)
        {
            errors.AddRange(this.ValidateCreation(creation));
        }

        return errors;
    }

    private IEnumerable<string> ValidateCreation(CreationRestriction creation)
    {
        if (creation.Mode != CreationMode.OnceUnderAncestor)
        {
            return creation.BoundaryTypes is null ? [] : ["Boundary document types can only be set with once under an ancestor."];
        }

        // Umbraco returns every document type for an empty list of keys; Normalize leaves no empty list.
        if (creation.BoundaryTypes is not { } keys)
        {
            return ["Once under an ancestor needs at least one boundary document type."];
        }

        Dictionary<Guid, IContentType> found = contentTypeService.GetMany(keys).ToDictionary(t => t.Key);
        return
        [
            .. keys.Where(key => !found.ContainsKey(key)).Select(key => $"The boundary document type {key} does not exist."),
            .. keys.Where(key => found.TryGetValue(key, out IContentType? type) && type.IsElement)
                .Select(key => $"The boundary document type {key} is an element type."),
        ];
    }

    private EffectiveRules Merge(
        IContentType contentType,
        Guid[] sources,
        IReadOnlyDictionary<Guid, DocTypeRuleSet> stored,
        IReadOnlyCollection<string> userGroupAliases)
    {
        Dictionary<Guid, PropertyRules> properties = MergeSections(sources, stored, rules => rules.Properties);
        Dictionary<Guid, ContainerRules> containers = MergeSections(sources, stored, rules => rules.Containers);

        // The document types of one call share the stored sections, so the effective ones are copies that a contributor can
        // change.
        var effective = new EffectiveRules(
            contentType.Key,
            stored.GetValueOrDefault(contentType.Key)?.Document ?? new DocumentRules(),
            properties.ToDictionary(
                pair => pair.Key,
                pair => new EffectivePropertyRules { Extra = EffectiveOnlyMembers.RemoveFrom(pair.Value.Extra) }),
            containers.ToDictionary(
                pair => pair.Key,
                pair => new EffectiveContainerRules { Extra = EffectiveOnlyMembers.RemoveFrom(pair.Value.Extra) }));

        foreach (IPropertyType propertyType in contentType.CompositionPropertyTypes.Where(p => !HideEligibility.CanHide(p)))
        {
            if (!effective.Properties.TryGetValue(propertyType.Key, out EffectivePropertyRules? section))
            {
                section = new EffectivePropertyRules();
                effective.Properties[propertyType.Key] = section;
            }

            section.CanHide = false;
        }

        // A contributor that fails, fails the request: the content editor then shows every property.
        var context = new EffectiveRulesContext(contentType, userGroupAliases, properties, containers);
        foreach (IEffectiveRulesContributor contributor in contributors)
        {
            contributor.Apply(effective, context);
        }

        return effective;
    }
}
