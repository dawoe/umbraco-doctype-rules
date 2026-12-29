// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Mandatory;

/// <summary>
/// Tests a site on which another package registers its own property validation after this one.
/// </summary>
[TestFixture]
internal sealed class MandatoryEnforcementBootTests : DocTypeRulesTestBase
{
    private readonly Mock<ILogger<MandatoryEnforcementCheck>> logger = new();

    /// <summary>
    /// The site starts, and the log has one warning.
    /// </summary>
    [Test]
    public void A_replaced_validation_is_warned_about_at_the_start() =>
        Assert.That(this.logger.Invocations.Select(call => call.Arguments[0]), Is.EqualTo(new object[] { LogLevel.Warning }));

    /// <inheritdoc />
    protected override void CustomTestSetup(IUmbracoBuilder builder)
    {
        base.CustomTestSetup(builder);
        builder.Services.AddSingleton<IPropertyValidationService, PropertyValidationService>();
        builder.Services.AddSingleton(this.logger.Object);
    }
}
