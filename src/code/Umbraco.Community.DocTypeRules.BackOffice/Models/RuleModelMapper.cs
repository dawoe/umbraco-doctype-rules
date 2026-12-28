// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Rules;

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// Maps between the API models and the rules.
/// </summary>
internal static class RuleModelMapper
{
    /// <summary>
    /// Maps a request model to rules. Properties and containers without a value are left out.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <returns>The rules.</returns>
    public static DocTypeRuleSet ToRules(RuleSetModel model) => new()
    {
        SchemaVersion = model.SchemaVersion,
        Document = new DocumentRules
        {
            PreventUnpublish = model.Document.PreventUnpublish,
            PreventDelete = model.Document.PreventDelete,
            HidePreview = model.Document.HidePreview,
            HideLinks = model.Document.HideLinks,
            Creation = model.Document.Creation is { } creation
                ? new CreationRestriction { Mode = creation.Mode, BoundaryTypes = creation.BoundaryTypes }
                : null,
            Extra = model.Document.Extra,
        },
        Properties = model.Properties
            .Where(pair => pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => new PropertyRules
            {
                HideForGroups = pair.Value.HideForGroups,
                ReadOnlyForGroups = pair.Value.ReadOnlyForGroups,
                Extra = pair.Value.Extra,
            }),
        Containers = model.Containers
            .Where(pair => pair.Value is not null)
            .ToDictionary(pair => pair.Key, pair => new ContainerRules { HideForGroups = pair.Value.HideForGroups, Extra = pair.Value.Extra }),
        Extra = model.Extra,
    };

    /// <summary>
    /// Maps rules and their warnings to a response model.
    /// </summary>
    /// <param name="rules">The rules.</param>
    /// <param name="warnings">The warnings.</param>
    /// <returns>The model.</returns>
    public static RulesResponseModel ToResponse(DocTypeRuleSet rules, IReadOnlyList<RuleWarning> warnings) => new()
    {
        Rules = new RuleSetModel
        {
            SchemaVersion = rules.SchemaVersion,
            Document = ToModel(rules.Document),
            Properties = ToModels(rules.Properties),
            Containers = ToModels(rules.Containers),
            Extra = rules.Extra,
        },
        Warnings =
        [
            .. warnings.Select(w => new RuleWarningModel
            {
                Code = w.Code,
                Message = w.Message,
                PropertyKey = w.PropertyKey,
                ContainerKey = w.ContainerKey,
            }),
        ],
    };

    /// <summary>
    /// Maps effective rules to their model.
    /// </summary>
    /// <param name="rules">The effective rules.</param>
    /// <returns>The model.</returns>
    public static EffectiveRulesModel ToModel(EffectiveRules rules) => new()
    {
        DocumentTypeKey = rules.DocumentTypeKey,
        Document = ToModel(rules.Document),
        Properties = rules.Properties.ToDictionary(
            pair => pair.Key,
            pair => new EffectivePropertyRulesModel
            {
                CanHide = pair.Value.CanHide,
                Hidden = pair.Value.Hidden,
                ReadOnly = pair.Value.ReadOnly,
                Extra = pair.Value.Extra,
            }),
        Containers = rules.Containers.ToDictionary(
            pair => pair.Key,
            pair => new EffectiveContainerRulesModel { Hidden = pair.Value.Hidden, Extra = pair.Value.Extra }),
    };

    private static DocumentRulesModel ToModel(DocumentRules rules) => new()
    {
        PreventUnpublish = rules.PreventUnpublish,
        PreventDelete = rules.PreventDelete,
        HidePreview = rules.HidePreview,
        HideLinks = rules.HideLinks,
        Creation = rules.Creation is { } creation
            ? new CreationRestrictionModel { Mode = creation.Mode, BoundaryTypes = creation.BoundaryTypes }
            : null,
        Extra = rules.Extra,
    };

    private static Dictionary<Guid, PropertyRulesModel> ToModels(Dictionary<Guid, PropertyRules> sections) =>
        sections.ToDictionary(pair => pair.Key, pair => new PropertyRulesModel
        {
            HideForGroups = pair.Value.HideForGroups,
            ReadOnlyForGroups = pair.Value.ReadOnlyForGroups,
            Extra = pair.Value.Extra,
        });

    private static Dictionary<Guid, ContainerRulesModel> ToModels(Dictionary<Guid, ContainerRules> sections) =>
        sections.ToDictionary(
            pair => pair.Key,
            pair => new ContainerRulesModel { HideForGroups = pair.Value.HideForGroups, Extra = pair.Value.Extra });
}
