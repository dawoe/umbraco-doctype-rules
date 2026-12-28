// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="PropertyValidationDecoration"/>.
/// </summary>
[TestFixture]
internal sealed class PropertyValidationDecorationTests
{
    private static readonly TestCaseData[] Registrations =
    [
        new TestCaseData((Action<IServiceCollection>)(s => s.AddSingleton<IPropertyValidationService, Original>())).SetArgDisplayNames("type"),
        new TestCaseData((Action<IServiceCollection>)(s => s.AddSingleton<IPropertyValidationService>(p => new Original(p.GetRequiredService<Marker>())))).SetArgDisplayNames("factory"),
        new TestCaseData((Action<IServiceCollection>)(s => s.AddSingleton<IPropertyValidationService>(new Original(new Marker("original"))))).SetArgDisplayNames("instance"),
    ];

    /// <summary>
    /// What is registered is wrapped, however it is registered. Resolving it does not resolve the rules service, which
    /// depends on services that need the validation themselves.
    /// </summary>
    /// <param name="register">Registers the original.</param>
    [TestCaseSource(nameof(Registrations))]
    public void The_registered_service_is_wrapped(Action<IServiceCollection> register)
    {
        ServiceCollection services = Services();
        register(services);

        PropertyValidationDecoration.Decorate(services);

        Assert.That(Resolve(services), Is.EqualTo("original"));
    }

    /// <summary>
    /// The last registration is the one Umbraco would use, so that one is wrapped. The others are gone.
    /// </summary>
    [Test]
    public void The_last_registration_is_wrapped_and_the_only_one_left()
    {
        ServiceCollection services = Services();
        services.AddSingleton<IPropertyValidationService>(new Original(new Marker("first")));
        services.AddSingleton<IPropertyValidationService>(new Original(new Marker("last")));

        PropertyValidationDecoration.Decorate(services);

        Assert.That(services.Count(d => d.ServiceType == typeof(IPropertyValidationService)), Is.EqualTo(1));
        Assert.That(Resolve(services), Is.EqualTo("last"));
    }

    /// <summary>
    /// The decorated service is one instance, as in Umbraco.
    /// </summary>
    [Test]
    public void The_service_is_a_singleton()
    {
        ServiceCollection services = Services();
        services.AddSingleton<IPropertyValidationService, Original>();

        PropertyValidationDecoration.Decorate(services);

        using ServiceProvider provider = services.BuildServiceProvider();
        IPropertyValidationService first = provider.GetRequiredService<IPropertyValidationService>();
        Assert.That(provider.GetRequiredService<IPropertyValidationService>(), Is.SameAs(first));
    }

    /// <summary>
    /// Without a registration there is nothing to enforce the rules with, which must not go unnoticed.
    /// </summary>
    [Test]
    public void Nothing_to_wrap_is_an_error() =>
        Assert.That(() => PropertyValidationDecoration.Decorate(new ServiceCollection()), Throws.InvalidOperationException);

    private static ServiceCollection Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new Marker("original"));
        services.AddSingleton<IDocTypeRulesService>(_ => throw new InvalidOperationException("The rules service is resolved too early."));
        return services;
    }

    // Returns the name of the original that the decorator reaches.
    private static string? Resolve(ServiceCollection services)
    {
        using ServiceProvider provider = services.BuildServiceProvider();
        IPropertyValidationService service = provider.GetRequiredService<IPropertyValidationService>();
        Assert.That(service, Is.TypeOf<ConditionalMandatoryValidationService>());
        PropertyType property = Add(Type("page"), "text");
        return service.ValidatePropertyValue(property, null, PropertyValidationContext.Empty()).Single().ErrorMessage;
    }

    private sealed record Marker(string Name);

    private sealed class Original(Marker marker) : IPropertyValidationService
    {
        public bool IsPropertyDataValid(IContent content, out IProperty[] invalidProperties, CultureImpact? impact) =>
            throw new NotSupportedException();

        public bool IsPropertyValid(IProperty property, PropertyValidationContext validationContext) => throw new NotSupportedException();

        public IEnumerable<ValidationResult> ValidatePropertyValue(
            IDataEditor editor,
            IDataType dataType,
            object? postedValue,
            bool isRequired,
            string? validationRegExp,
            string? isRequiredMessage,
            string? validationRegExpMessage,
            PropertyValidationContext validationContext) => throw new NotSupportedException();

        public IEnumerable<ValidationResult> ValidatePropertyValue(
            IPropertyType propertyType,
            object? postedValue,
            PropertyValidationContext validationContext) => [new ValidationResult(marker.Name)];
    }
}
