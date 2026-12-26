// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

/// <summary>
/// Migrates the rules table when Umbraco starts at runtime level <see cref="RuntimeLevel.Run"/>. A failure is logged
/// and does not stop the site.
/// </summary>
/// <param name="providerSelector">The database provider selector.</param>
/// <param name="connectionStrings">Umbraco's connection string options.</param>
/// <param name="serviceProvider">The service provider; the context factory is resolved from it after a provider matched.</param>
/// <param name="startup">Is told that the site runs, whether or not the migration succeeds.</param>
/// <param name="logger">The logger.</param>
internal sealed class RulesMigrationHandler(
    RulesDatabaseProviderSelector providerSelector,
    IOptionsMonitor<ConnectionStrings> connectionStrings,
    IServiceProvider serviceProvider,
    RulesStartupState startup,
    ILogger<RulesMigrationHandler> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartingNotification>
{
    /// <summary>
    /// Gets or sets the migration call. Defaults to <c>Database.MigrateAsync</c>; unit tests replace it.
    /// </summary>
    internal Func<DocTypeRulesDbContext, CancellationToken, Task> MigrateAsync { get; set; } =
        (dbContext, cancellationToken) => dbContext.Database.MigrateAsync(cancellationToken);

    /// <inheritdoc />
    public async Task HandleAsync(UmbracoApplicationStartingNotification notification, CancellationToken cancellationToken)
    {
        if (notification.RuntimeLevel != RuntimeLevel.Run)
        {
            return;
        }

        startup.MarkStarted();

        try
        {
            var providerName = connectionStrings.CurrentValue.ProviderName;
            if (providerSelector.Select(providerName) is null)
            {
                logger.LogError(
                    "Doctype Rules: no database provider is registered for '{ProviderName}'. The rules table is not migrated.",
                    providerName);
                return;
            }

            IDbContextFactory<DocTypeRulesDbContext> factory =
                serviceProvider.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>();
            await using DocTypeRulesDbContext dbContext = await factory.CreateDbContextAsync(cancellationToken);
            await this.MigrateAsync(dbContext, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Doctype Rules: migrating the rules table failed.");
        }
    }
}
