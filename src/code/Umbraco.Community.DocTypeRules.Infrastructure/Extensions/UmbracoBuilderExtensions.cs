// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Community.DocTypeRules.Core.Creation;
using Umbraco.Community.DocTypeRules.Core.Protection;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Conditions;
using Umbraco.Community.DocTypeRules.Infrastructure.Creation;
using Umbraco.Community.DocTypeRules.Infrastructure.Groups;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Protection;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using Umbraco.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Extensions;

/// <summary>
/// Extension methods for <see cref="IUmbracoBuilder"/>.
/// </summary>
internal static class UmbracoBuilderExtensions
{
    /// <summary>
    /// Registers the Doctype Rules services with the Umbraco builder.
    /// </summary>
    /// <param name="builder">A <see cref="IUmbracoBuilder"/>.</param>
    /// <returns>Updated <see cref="IUmbracoBuilder"/>.</returns>
    public static IUmbracoBuilder AddDocTypeRules(this IUmbracoBuilder builder)
    {
        AddRulesPersistence(builder);
        AddRulesStore(builder);
        AddRulesService(builder);
        AddProtection(builder);
        AddCreation(builder);
        AddGroupRules(builder);
        AddConditionalDisplay(builder);
        AddConditionalMandatory(builder);
        return builder;
    }

    /// <summary>
    /// Registers the rules database context, the provider selection and the migration at startup.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddRulesPersistence(IUmbracoBuilder builder)
    {
        // Database providers are registered with Add (not TryAdd), so several can exist; the selector picks the last
        // registered one for Umbraco's provider name.
        builder.Services.AddSingleton<RulesDatabaseProviderSelector>();
        builder.Services.AddSingleton<RulesStartupState>();

        // The options action runs when the pooled factory is first resolved. With no matching provider the options
        // stay unconfigured.
        builder.Services.AddUmbracoDbContext<DocTypeRulesDbContext>(
            (DbContextOptionsBuilder options, string? connectionString, string? providerName, IServiceProvider? serviceProvider) =>
            {
                if (serviceProvider is null || string.IsNullOrEmpty(connectionString))
                {
                    return;
                }

                serviceProvider.GetRequiredService<RulesDatabaseProviderSelector>()
                    .Select(providerName)?
                    .ConfigureDbContext(options, connectionString);
            });

        builder.AddNotificationAsyncHandler<UmbracoApplicationStartingNotification, RulesMigrationHandler>();
    }

    /// <summary>
    /// Registers the rules store and its cache. Umbraco's type scan finds the cache refresher.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddRulesStore(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<RuleSetSerializer>();
        builder.Services.AddSingleton<DocTypeRulesCache>();
        builder.Services.AddSingleton<IRulesChangeNotifier, DistributedRulesChangeNotifier>();
        builder.Services.AddSingleton<IDocTypeRulesStore, DocTypeRulesStore>();
    }

    /// <summary>
    /// Registers the rules service, and what follows changes of document types: the clean-up of rules and the count.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddRulesService(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<IDocTypeRulesService, DocTypeRulesService>();
        builder.Services.AddSingleton<ContentTypeChanges>();
        builder.AddNotificationHandler<ContentTypeCacheRefresherNotification, ContentTypeChangesHandler>();
        builder.AddNotificationHandler<DataTypeCacheRefresherNotification, ContentTypeChangesHandler>();
        builder.AddNotificationAsyncHandler<ContentTypeSavedNotification, ContentTypeSavedHandler>();
        builder.AddNotificationAsyncHandler<ContentTypeDeletedNotification, ContentTypeDeletedHandler>();
    }

    /// <summary>
    /// Registers what the protection rules need and the handler that enforces them.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddProtection(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<IProtectedTypesProvider, ProtectedTypesProvider>();
        builder.Services.AddSingleton<IProtectedContentQuery, ProtectedContentQuery>();
        builder.Services.AddSingleton<ProtectionDecision>();
        builder.AddNotificationAsyncHandler<ContentUnpublishingNotification, ProtectionNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentPublishingNotification, ProtectionNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentMovingToRecycleBinNotification, ProtectionNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentDeletingNotification, ProtectionNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentEmptyingRecycleBinNotification, ProtectionNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentTypeDeletingNotification, ProtectionNotificationHandler>();
    }

    /// <summary>
    /// Registers what resolves the user group rules for the current user, and what warns about those that do less than they seem to.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddGroupRules(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<IEffectiveRulesContributor, GroupRulesContributor>();
        builder.Services.AddSingleton<IRuleWarningProvider, GroupRulesWarningProvider>();
    }

    /// <summary>
    /// Registers what the creation restrictions need, and the filter and the handler that enforce them.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddCreation(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<ICreationRestrictionsProvider, CreationRestrictionsProvider>();
        builder.Services.AddSingleton<ICreationCountQuery, CreationCountQuery>();
        builder.Services.AddSingleton<CreationDecision>();

        // Only a default: the back office composer replaces it, whichever of the two composers runs first.
        builder.Services.TryAddSingleton<IMovingPageAccessor, NoMovingPageAccessor>();
        builder.ContentTypeFilters().Append<CreationRestrictionFilter>();
        builder.AddNotificationAsyncHandler<ContentSavingNotification, CreationNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentCopyingNotification, CreationNotificationHandler>();
        builder.AddNotificationAsyncHandler<ContentMovingNotification, CreationNotificationHandler>();
    }

    /// <summary>
    /// Registers what resolves the "show only when" rules and warns about those that are ignored.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddConditionalDisplay(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<IEffectiveRulesContributor, ShowWhenContributor>();
        builder.Services.AddSingleton<IRuleWarningProvider, ShowWhenWarningProvider>();
    }

    /// <summary>
    /// Registers what resolves the "mandatory when" rules and warns about those that are ignored, and adds the rules to
    /// Umbraco's property validation, which refuses a publish. At start-up it is checked that they are still there.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    private static void AddConditionalMandatory(IUmbracoBuilder builder)
    {
        builder.Services.AddSingleton<IEffectiveRulesContributor, MandatoryWhenContributor>();
        builder.Services.AddSingleton<IRuleWarningProvider, MandatoryWhenWarningProvider>();
        PropertyValidationDecoration.Decorate(builder.Services);
        builder.AddNotificationHandler<UmbracoApplicationStartingNotification, MandatoryEnforcementCheck>();
    }
}
