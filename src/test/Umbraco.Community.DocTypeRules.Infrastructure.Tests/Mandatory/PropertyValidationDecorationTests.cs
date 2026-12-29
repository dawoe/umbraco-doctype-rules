// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.Notifications;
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

    /// <summary>
    /// At start-up there is a warning when the validation with the rules is not used, because another package registered its
    /// own after it. One that is put around it is fine.
    /// </summary>
    /// <param name="change">What another package does afterwards.</param>
    /// <param name="warns">Whether there is a warning.</param>
    [TestCase("nothing", false)]
    [TestCase("wrap", false)]
    [TestCase("replace", true)]
    [TestCase("add", true)]
    [TestCase("break", true)]
    public void A_validation_without_the_rules_is_warned_about(string change, bool warns)
    {
        var logger = new Mock<ILogger<MandatoryEnforcementCheck>>();
        ServiceCollection services = Services();
        services.AddSingleton<IPropertyValidationService, Original>();
        PropertyValidationDecoration.Decorate(services);
        ServiceDescriptor ours = services.Single(d => d.ServiceType == typeof(IPropertyValidationService));
        if (change is not ("nothing" or "add"))
        {
            services.Remove(ours);
        }

        switch (change)
        {
            case "wrap":
                services.AddSingleton<IPropertyValidationService>(p =>
                    new Original(new Marker(ours.ImplementationFactory!(p).GetType().Name)));
                break;
            case "replace" or "add":
                services.AddSingleton<IPropertyValidationService, Original>();
                break;
            case "break":
                services.AddSingleton<IPropertyValidationService>(_ => throw new InvalidOperationException("broken"));
                break;
        }

        using ServiceProvider provider = services.BuildServiceProvider();
        var check = new MandatoryEnforcementCheck(provider, provider.GetRequiredService<MandatoryEnforcement>(), logger.Object);

        check.Handle(new UmbracoApplicationStartingNotification(RuntimeLevel.Install, false));
        Assert.That(logger.Invocations, Is.Empty, "Nothing is published before Umbraco runs.");

        check.Handle(new UmbracoApplicationStartingNotification(RuntimeLevel.Run, false));
        Assert.That(
            logger.Invocations.Select(call => call.Arguments[0]),
            Is.EqualTo(warns ? new object[] { LogLevel.Warning } : []));
    }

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
