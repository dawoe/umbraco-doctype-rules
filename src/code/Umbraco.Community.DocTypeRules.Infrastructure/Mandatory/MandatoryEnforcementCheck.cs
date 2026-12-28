// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Warns at start-up when Umbraco does not get the property validation with the "mandatory when" rules, because a composer
/// registered another one after it. Without the warning nobody would notice that nothing is refused.
/// </summary>
/// <param name="services">The service provider.</param>
/// <param name="enforcement">Tells whether the validation with the rules was created.</param>
/// <param name="logger">The logger.</param>
internal sealed class MandatoryEnforcementCheck(
    IServiceProvider services,
    MandatoryEnforcement enforcement,
    ILogger<MandatoryEnforcementCheck> logger)
    : INotificationHandler<UmbracoApplicationStartingNotification>
{
    /// <inheritdoc />
    public void Handle(UmbracoApplicationStartingNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        if (notification.RuntimeLevel != RuntimeLevel.Run)
        {
            return;
        }

        string? registered = null;
        Exception? failure = null;
        try
        {
            registered = services.GetRequiredService<IPropertyValidationService>().GetType().FullName;
        }
        catch (Exception ex)
        {
            // The site starts as it would without this check.
            failure = ex;
        }

        // A decorator that creates what it wraps later than itself is not distinguished from a replacement.
        if (failure is not null || !enforcement.IsCreated)
        {
            logger.LogWarning(
                failure,
                "Doctype Rules: could not confirm that \"mandatory when\" is enforced when a page is published. The registered {Service} is {Implementation}; if it does not use the one that was registered before it, a page with an empty field can be published.",
                nameof(IPropertyValidationService),
                registered ?? "not available");
        }
    }
}
