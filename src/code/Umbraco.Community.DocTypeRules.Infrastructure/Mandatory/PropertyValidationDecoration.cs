// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Puts <see cref="ConditionalMandatoryValidationService"/> around the registered property validation.
/// </summary>
internal static class PropertyValidationDecoration
{
    /// <summary>
    /// Replaces the registration of <see cref="IPropertyValidationService"/>. The last one is wrapped, which is the one that
    /// would be resolved.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <exception cref="InvalidOperationException">Nothing is registered, so there is nothing to add the rules to.</exception>
    public static void Decorate(IServiceCollection services)
    {
        ServiceDescriptor original = services.LastOrDefault(d => d.ServiceType == typeof(IPropertyValidationService) && !d.IsKeyedService)
            ?? throw new InvalidOperationException(
                $"Doctype Rules: {nameof(IPropertyValidationService)} is not registered, so \"mandatory when\" cannot be enforced.");

        services.RemoveAll<IPropertyValidationService>();
        services.TryAddSingleton<MandatoryEnforcement>();
        services.AddSingleton<IPropertyValidationService>(provider =>
        {
            var decorator = new ConditionalMandatoryValidationService(Create(original, provider), provider);
            provider.GetRequiredService<MandatoryEnforcement>().MarkCreated();
            return decorator;
        });
    }

    private static IPropertyValidationService Create(ServiceDescriptor original, IServiceProvider provider) =>
        (IPropertyValidationService)(original.ImplementationInstance
            ?? original.ImplementationFactory?.Invoke(provider)
            ?? ActivatorUtilities.CreateInstance(provider, original.ImplementationType!));
}
