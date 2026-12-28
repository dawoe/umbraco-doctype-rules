// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Validation;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Community.DocTypeRules.Core.Conditions;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using static Umbraco.Community.DocTypeRules.Infrastructure.Tests.Conditions.ConditionTestTypes;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// Tests for <see cref="ConditionalMandatoryValidationService"/>. The page has a toggle <c>toggle</c> and a text
/// <c>text</c> that is mandatory while the toggle is on.
/// </summary>
[TestFixture]
internal sealed class ConditionalMandatoryValidationServiceTests
{
    private const string TextEditor = "Umbraco.TextBox";
    private const string Danish = "da";
    private const string English = "en-US";

    private static readonly CultureImpactFactory Impacts =
        new(Mock.Of<IOptionsMonitor<ContentSettings>>(m => m.CurrentValue == new ContentSettings()));

    private readonly List<RequiredCheck> checks = [];
    private Mock<IPropertyValidationService> original = null!;
    private Mock<IDocTypeRulesService> rulesService = null!;
    private Mock<IDocTypeRulesStore> store = null!;
    private Mock<ILanguageService> languages = null!;
    private Mock<IDataTypeService> dataTypes = null!;
    private Mock<IDataEditor> editor = null!;
    private Mock<ILogger<ConditionalMandatoryValidationService>> logger = null!;
    private Mock<ILogger<ConditionalMandatoryRules>> rulesLogger = null!;
    private Mock<IContent> content = null!;
    private EffectivePropertyRules rules = null!;
    private IProperty toggle = null!;
    private IProperty text = null!;
    private bool hasRules;
    private string? otherProblem;

    /// <summary>
    /// Creates an original that finds everything valid and answers that null and empty text are missing.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.checks.Clear();
        this.hasRules = true;
        this.otherProblem = null;
        this.logger = new Mock<ILogger<ConditionalMandatoryValidationService>>();
        this.rulesLogger = new Mock<ILogger<ConditionalMandatoryRules>>();
        this.editor = new Mock<IDataEditor>();
        this.editor.SetupGet(e => e.Alias).Returns(TextEditor);
        this.languages = new Mock<ILanguageService>();
        this.languages.Setup(l => l.GetDefaultIsoCodeAsync()).ReturnsAsync(English);
        this.store = new Mock<IDocTypeRulesStore>();
        this.store
            .Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Dictionary<Guid, DocTypeRuleSet?>
            {
                [Guid.NewGuid()] = new() { Properties = new() { [Guid.NewGuid()] = new() { MandatoryWhen = [new RuleCondition()] } } },
            });
        this.dataTypes = new Mock<IDataTypeService>();
        this.dataTypes.Setup(d => d.GetAsync(It.IsAny<Guid>())).ReturnsAsync(Mock.Of<IDataType>());

        this.original = new Mock<IPropertyValidationService>();
        this.OriginalAnswers(true);
        this.original
            .Setup(o => o.ValidatePropertyValue(
                It.IsAny<IDataEditor>(),
                It.IsAny<IDataType>(),
                It.IsAny<object?>(),
                It.IsAny<bool>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<PropertyValidationContext>()))
            .Returns((IDataEditor _, IDataType _, object? value, bool required, string? regExp, string? message, string? _, PropertyValidationContext context) =>
            {
                IEnumerable<ValidationResult> results = this.otherProblem is null ? [] : [new ValidationResult(this.otherProblem)];
                if (!required)
                {
                    return results;
                }

                this.checks.Add(new RequiredCheck(value, required, regExp, message, context));
                return string.IsNullOrEmpty(value as string) ? results.Append(new ValidationResult("missing")) : results;
            });

        this.CreatePage(textVaries: false, toggleVaries: false);

        this.rulesService = new Mock<IDocTypeRulesService>();
        this.rulesService
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> keys, IReadOnlyCollection<string> _, CancellationToken _) =>
            {
                Dictionary<Guid, EffectivePropertyRules> properties = this.hasRules ? new() { [this.text.PropertyType.Key] = this.rules } : [];
                return [new EffectiveRules(keys.Single(), new DocumentRules(), properties, [])];
            });
    }

    /// <summary>
    /// The members about one value or one property give the original's answer for the same arguments.
    /// </summary>
    [Test]
    public void The_other_members_forward()
    {
        var context = PropertyValidationContext.Empty();
        IDataType dataType = Mock.Of<IDataType>();
        ValidationResult[] ofValue = [new("value")];
        ValidationResult[] ofType = [new("type")];
        this.original.Setup(o => o.IsPropertyValid(this.text, context)).Returns(true);
        this.original.Setup(o => o.ValidatePropertyValue(this.editor.Object, dataType, "v", true, "r", "m", "rm", context)).Returns(ofValue);
        this.original.Setup(o => o.ValidatePropertyValue(this.text.PropertyType, "v", context)).Returns(ofType);
        ConditionalMandatoryValidationService service = this.Service();

        Assert.Multiple(() =>
        {
            Assert.That(service.IsPropertyValid(this.text, context), Is.True);
            Assert.That(service.IsPropertyValid(this.toggle, context), Is.False);
            Assert.That(service.ValidatePropertyValue(this.editor.Object, dataType, "v", true, "r", "m", "rm", context), Is.EqualTo(ofValue));
            Assert.That(service.ValidatePropertyValue(this.text.PropertyType, "v", context), Is.EqualTo(ofType));
        });
    }

    /// <summary>
    /// Without rules the original's answer and array are returned as they are.
    /// </summary>
    /// <param name="valid">The original's answer.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void Without_rules_the_original_decides(bool valid)
    {
        this.hasRules = false;
        this.Toggle(true);
        IProperty[] invalid = valid ? [] : [this.toggle];
        this.OriginalAnswers(valid, invalid);

        bool answer = this.Service().IsPropertyDataValid(this.content.Object, out IProperty[] result, Impacts.ImpactInvariant());

        Assert.That(answer, Is.EqualTo(valid));
        Assert.That(result, Is.SameAs(invalid));
        Assert.That(this.checks, Is.Empty);
    }

    /// <summary>
    /// Umbraco validates nothing without an impact, so the rules are not read.
    /// </summary>
    [Test]
    public void Without_an_impact_the_rules_are_not_read()
    {
        this.Toggle(true);

        this.AssertValid(null);

        this.rulesService.VerifyNoOtherCalls();
    }

    /// <summary>
    /// The text is missing only while the toggle is on and the text is empty.
    /// </summary>
    /// <param name="on">Whether the toggle is on.</param>
    /// <param name="value">The text.</param>
    /// <param name="valid">Whether the page can be published.</param>
    [TestCase(true, null, false)]
    [TestCase(true, "", false)]
    [TestCase(true, "filled", true)]
    [TestCase(false, null, true)]
    public void An_empty_property_is_invalid_while_its_condition_holds(bool on, string? value, bool valid)
    {
        this.Toggle(on);
        this.text.SetValue(value);

        bool answer = this.Service().IsPropertyDataValid(this.content.Object, out IProperty[] invalid, Impacts.ImpactInvariant());

        Assert.That(answer, Is.EqualTo(valid));
        Assert.That(invalid, valid ? Is.Empty : Is.EqualTo(new[] { this.text }));
    }

    /// <summary>
    /// "Empty" is asked of the original as Umbraco's own mandatory would ask it, without the regular expression.
    /// </summary>
    [Test]
    public void The_original_decides_what_is_empty()
    {
        this.Toggle(true);
        this.text.PropertyType.MandatoryMessage = "Fill it in";
        this.text.PropertyType.ValidationRegExp = "[0-9]+";

        this.AssertInvalid(Impacts.ImpactInvariant());

        RequiredCheck check = this.checks.Single();
        Assert.Multiple(() =>
        {
            Assert.That(check.Required, Is.True);
            Assert.That(check.RegExp, Is.Null);
            Assert.That(check.Message, Is.EqualTo("Fill it in"));
            Assert.That(check.Context.Culture, Is.Null);
            Assert.That(check.Context.CulturesBeingValidated, Is.Empty);
        });
        this.dataTypes.Verify(d => d.GetAsync(this.text.PropertyType.DataTypeKey), Times.Once);
    }

    /// <summary>
    /// What the original found stays in the array, and comes first.
    /// </summary>
    [Test]
    public void The_properties_the_original_found_are_kept()
    {
        this.Toggle(true);
        this.OriginalAnswers(false, this.toggle);

        bool answer = this.Service().IsPropertyDataValid(this.content.Object, out IProperty[] invalid, Impacts.ImpactInvariant());

        Assert.That(answer, Is.False);
        Assert.That(invalid, Is.EqualTo(new[] { this.toggle, this.text }));
    }

    /// <summary>
    /// A property the original already found is listed once and not checked again.
    /// </summary>
    [Test]
    public void A_property_the_original_found_is_not_checked_again()
    {
        this.Toggle(true);
        this.OriginalAnswers(false, this.text);

        this.AssertInvalid(Impacts.ImpactInvariant());

        Assert.That(this.checks, Is.Empty);
    }

    /// <summary>
    /// A property hidden by its own "show only when" is not mandatory.
    /// </summary>
    [Test]
    public void A_property_that_is_not_shown_is_not_mandatory()
    {
        this.Toggle(true);
        this.rules.ShowWhen = [Condition(ConditionComparison.IsNotEmpty, null, "other")];

        this.AssertValid(Impacts.ImpactInvariant());
    }

    /// <summary>
    /// With the invariant impact, a property that varies is not judged, as in Umbraco.
    /// </summary>
    [Test]
    public void A_varying_property_is_not_judged_for_the_invariant_impact()
    {
        this.CreatePage(textVaries: true, toggleVaries: false);
        this.Toggle(true);

        this.AssertValid(Impacts.ImpactInvariant());
    }

    /// <summary>
    /// Publishing one language judges the values of that language only.
    /// </summary>
    [Test]
    public void Only_the_published_language_is_judged()
    {
        this.CreatePage(textVaries: true, toggleVaries: true);
        this.Toggle(true, Danish);
        this.Toggle(false, English);

        this.AssertInvalid(Impacts.ImpactExplicit(Danish, false));
        this.AssertValid(Impacts.ImpactExplicit(English, true));

        this.content.Verify(c => c.GetValue("toggle", Danish, null, false), Times.Once);
        this.content.Verify(c => c.GetValue("toggle", English, null, false), Times.Once);
        this.content.Verify(c => c.GetValue("toggle", null, It.IsAny<string?>(), It.IsAny<bool>()), Times.Never);
        Assert.That(this.checks.Single().Context.Culture, Is.EqualTo(Danish));
    }

    /// <summary>
    /// A language without any value is judged on the invariant trigger, and its missing text counts as empty.
    /// </summary>
    [Test]
    public void A_language_without_values_is_judged_on_an_invariant_trigger()
    {
        this.CreatePage(textVaries: true, toggleVaries: false);
        this.Toggle(true);
        this.text.SetValue("filled", English);

        this.AssertInvalid(Impacts.ImpactExplicit(Danish, false));
        this.AssertValid(Impacts.ImpactExplicit(English, true));

        this.content.Verify(c => c.GetValue("toggle", null, null, false), Times.Exactly(2));
        this.content.Verify(c => c.GetValue("toggle", It.IsNotNull<string>(), It.IsAny<string?>(), It.IsAny<bool>()), Times.Never);
    }

    /// <summary>
    /// With a language, an invariant property is judged when Umbraco judges it: with the default language, or while the
    /// page is not published.
    /// </summary>
    /// <param name="defaultLanguage">Whether the default language is published.</param>
    /// <param name="published">Whether the page is published already.</param>
    /// <param name="valid">Whether the language can be published.</param>
    [TestCase(true, true, false)]
    [TestCase(false, false, false)]
    [TestCase(false, true, true)]
    public void An_invariant_property_is_judged_with_a_language_when_Umbraco_does(bool defaultLanguage, bool published, bool valid)
    {
        this.Toggle(true);
        this.content.SetupGet(c => c.Published).Returns(published);
        CultureImpact impact = Impacts.ImpactExplicit(Danish, defaultLanguage);

        if (valid)
        {
            this.AssertValid(impact);
        }
        else
        {
            this.AssertInvalid(impact);
        }
    }

    /// <summary>
    /// Umbraco's publish says "default" for a mandatory language. The invariant values go live with the default language
    /// also when that one is not mandatory, so they are judged then.
    /// </summary>
    /// <param name="language">The published language.</param>
    [TestCase(English)]
    [TestCase("EN-us")]
    public void An_invariant_property_is_judged_with_the_default_language_that_is_not_mandatory(string language)
    {
        this.Toggle(true);
        this.content.SetupGet(c => c.Published).Returns(true);

        this.AssertInvalid(Impacts.ImpactExplicit(language, false));

        PropertyValidationContext context = this.checks.Single().Context;
        Assert.That(context.Culture, Is.Null);
        Assert.That(context.CulturesBeingValidated, Is.Empty);
    }

    /// <summary>
    /// Umbraco does not validate the invariant values there, so another problem with the value, such as its length, is left
    /// to Umbraco. Only an empty value refuses the publish.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="valid">Whether the language can be published.</param>
    [TestCase("too long", true)]
    [TestCase(null, false)]
    public void Another_problem_with_a_value_does_not_make_it_empty(string? value, bool valid)
    {
        this.Toggle(true);
        this.text.SetValue(value);
        this.content.SetupGet(c => c.Published).Returns(true);
        this.otherProblem = "invalid";

        Assert.That(
            this.Service().IsPropertyDataValid(this.content.Object, out _, Impacts.ImpactExplicit(English, false)),
            Is.EqualTo(valid));
    }

    /// <summary>
    /// Without the default language, the invariant values of a published page do not go live, so they are not judged.
    /// </summary>
    [Test]
    public void An_invariant_property_is_not_judged_with_another_language_of_a_published_page()
    {
        this.Toggle(true);
        this.content.SetupGet(c => c.Published).Returns(true);

        this.AssertValid(Impacts.ImpactExplicit(Danish, false));

        Assert.That(this.checks, Is.Empty);
    }

    /// <summary>
    /// A default language that cannot be read is logged, and Umbraco's answer stands.
    /// </summary>
    [Test]
    public void An_unreadable_default_language_leaves_the_answer_to_the_original()
    {
        this.Toggle(true);
        this.content.SetupGet(c => c.Published).Returns(true);
        this.languages.Setup(l => l.GetDefaultIsoCodeAsync()).ThrowsAsync(new InvalidOperationException("broken"));

        this.AssertValid(Impacts.ImpactExplicit(English, false));

        this.VerifyErrors(this.logger, Times.Once(), this.content.Object.Key.ToString());
    }

    /// <summary>
    /// On a site without the rule, a validation reads neither the effective rules nor anything else of the page.
    /// </summary>
    [Test]
    public void Without_a_stored_rule_the_effective_rules_are_not_read()
    {
        this.Toggle(true);
        this.store.Setup(s => s.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<Guid, DocTypeRuleSet?>());

        this.AssertValid(Impacts.ImpactExplicit(English, true));

        this.rulesService.VerifyNoOtherCalls();
        this.languages.VerifyNoOtherCalls();
        this.dataTypes.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Umbraco always judges an invariant property whose editor merges values per language, such as a block list, and
    /// tells the editor which language is published.
    /// </summary>
    [Test]
    public void An_invariant_property_that_merges_languages_is_always_judged()
    {
        this.Toggle(true);
        this.content.SetupGet(c => c.Published).Returns(true);
        this.editor.Setup(e => e.CanMergePartialPropertyValues(this.text.PropertyType)).Returns(true);

        this.AssertInvalid(Impacts.ImpactExplicit(Danish, false));

        PropertyValidationContext context = this.checks.Single().Context;
        Assert.That(context.Culture, Is.Null);
        Assert.That(context.CulturesBeingValidated, Is.EqualTo(new[] { Danish }));
    }

    /// <summary>
    /// With the impact on all languages, one language with a missing text is enough, and the property is listed once.
    /// </summary>
    /// <param name="inEnglishToo">Whether the text is missing in the other language too.</param>
    [Test]
    public void All_languages_are_judged_for_the_impact_on_all([Values] bool inEnglishToo)
    {
        this.CreatePage(textVaries: true, toggleVaries: true);
        this.Toggle(true, Danish);
        this.Toggle(inEnglishToo, English);

        this.AssertInvalid(Impacts.ImpactAll());
    }

    /// <summary>
    /// The impact on all languages includes the invariant values.
    /// </summary>
    [Test]
    public void An_invariant_property_is_judged_for_the_impact_on_all()
    {
        this.Toggle(true);

        this.AssertInvalid(Impacts.ImpactAll());
    }

    /// <summary>
    /// A property whose editor is not installed cannot be filled in, so Umbraco's answer stands.
    /// </summary>
    [Test]
    public void A_missing_editor_leaves_the_answer_to_the_original()
    {
        this.Toggle(true);
        this.editor.SetupGet(e => e.Alias).Returns("Other.Editor");

        this.AssertValid(Impacts.ImpactInvariant());
        this.AssertValid(Impacts.ImpactExplicit(Danish, true));

        this.VerifyErrors(this.logger, Times.Never());
    }

    /// <summary>
    /// A property whose data type is gone cannot be filled in, so Umbraco's answer stands.
    /// </summary>
    [Test]
    public void A_missing_data_type_leaves_the_answer_to_the_original()
    {
        this.Toggle(true);
        this.dataTypes.Setup(d => d.GetAsync(It.IsAny<Guid>())).ReturnsAsync((IDataType?)null);

        this.AssertValid(Impacts.ImpactInvariant());

        this.VerifyErrors(this.logger, Times.Never());
    }

    /// <summary>
    /// Rules that cannot be read make nothing mandatory, which is logged once per check.
    /// </summary>
    [Test]
    public void Unreadable_rules_leave_the_answer_to_the_original()
    {
        this.Toggle(true);
        this.rulesService
            .Setup(s => s.GetEffectiveAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("no table"));

        this.AssertValid(Impacts.ImpactInvariant());

        this.VerifyErrors(this.rulesLogger, Times.Once());
        this.VerifyErrors(this.logger, Times.Never());
    }

    /// <summary>
    /// A check of the package that fails is logged with the page, and leaves the answer and the array of the original.
    /// </summary>
    /// <param name="valid">The original's answer.</param>
    [TestCase(true)]
    [TestCase(false)]
    public void A_failing_check_leaves_the_answer_to_the_original(bool valid)
    {
        this.Toggle(true);
        IProperty[] found = valid ? [] : [this.toggle];
        this.OriginalAnswers(valid, found);
        this.dataTypes.Setup(d => d.GetAsync(It.IsAny<Guid>())).ThrowsAsync(new InvalidOperationException("broken"));

        bool answer = this.Service().IsPropertyDataValid(this.content.Object, out IProperty[] invalid, Impacts.ImpactInvariant());

        Assert.That(answer, Is.EqualTo(valid));
        Assert.That(invalid, Is.SameAs(found));
        this.VerifyErrors(this.logger, Times.Once(), this.content.Object.Key.ToString());
    }

    /// <summary>
    /// A failure at first use, such as while the site starts, is not remembered.
    /// </summary>
    [Test]
    public void A_failure_to_get_the_rules_service_is_not_kept()
    {
        this.Toggle(true);
        bool broken = true;
        ConditionalMandatoryValidationService service = this.Service(_ => broken ? throw new InvalidOperationException("not yet") : this.rulesService.Object);

        Assert.That(service.IsPropertyDataValid(this.content.Object, out _, Impacts.ImpactInvariant()), Is.True);
        broken = false;
        Assert.That(service.IsPropertyDataValid(this.content.Object, out _, Impacts.ImpactInvariant()), Is.False);
    }

    /// <summary>
    /// An exception of Umbraco's own validation is not hidden.
    /// </summary>
    [Test]
    public void An_exception_of_the_original_propagates()
    {
        IProperty[] none = [];
        this.original
            .Setup(o => o.IsPropertyDataValid(It.IsAny<IContent>(), out none, It.IsAny<CultureImpact?>()))
            .Throws(new InvalidOperationException("Umbraco"));

        Assert.That(
            () => this.Service().IsPropertyDataValid(this.content.Object, out _, Impacts.ImpactInvariant()),
            Throws.InvalidOperationException.With.Message.EqualTo("Umbraco"));
    }

    private static EffectiveCondition Condition(ConditionComparison comparison, string? value, string trigger = "toggle") => new()
    {
        TriggerAlias = trigger,
        Kind = value is null ? TriggerKind.Text : TriggerKind.Boolean,
        Comparison = comparison,
        Value = value,
    };

    private void CreatePage(bool textVaries, bool toggleVaries)
    {
        static ContentVariation Variation(bool varies) => varies ? ContentVariation.Culture : ContentVariation.Nothing;

        ContentType type = Type("page", ContentVariation.Culture);
        this.toggle = new Property(Add(type, "toggle", "Umbraco.TrueFalse", Variation(toggleVaries)));
        this.text = new Property(Add(type, "text", TextEditor, Variation(textVaries)));
        this.text.PropertyType.DataTypeKey = Guid.NewGuid();
        EffectiveCondition condition = Condition(ConditionComparison.Equals, "true");
        condition.VariesByCulture = textVaries;
        condition.TriggerVariesByCulture = toggleVaries;
        this.rules = new EffectivePropertyRules { MandatoryWhen = [condition] };

        var properties = new PropertyCollection([this.toggle, this.text]);
        this.content = new Mock<IContent>();
        this.content.SetupGet(c => c.Key).Returns(Guid.NewGuid());
        this.content.SetupGet(c => c.ContentType).Returns(Mock.Of<ISimpleContentType>(t => t.Key == type.Key));
        this.content.SetupGet(c => c.Properties).Returns(properties);
        this.content.SetupGet(c => c.AvailableCultures).Returns([English, Danish]);
        this.content
            .Setup(c => c.GetValue(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<bool>()))
            .Returns((string alias, string? culture, string? segment, bool published) =>
                properties.TryGetValue(alias, out IProperty? property) ? property.GetValue(culture, segment, published) : null);
    }

    private void Toggle(bool on, string? culture = null) => this.toggle.SetValue(on ? "1" : "0", culture);

    private void OriginalAnswers(bool valid, params IProperty[] invalid) =>
        this.original.Setup(o => o.IsPropertyDataValid(It.IsAny<IContent>(), out invalid, It.IsAny<CultureImpact?>())).Returns(valid);

    private ConditionalMandatoryValidationService Service(Func<IServiceProvider, IDocTypeRulesService>? getRules = null)
    {
        var services = new ServiceCollection();
        services.AddTransient(getRules ?? (_ => this.rulesService.Object));
        services.AddSingleton(Mock.Of<IRuntimeState>(r => r.Level == RuntimeLevel.Run && r.Reason == RuntimeLevelReason.Run));
        services.AddSingleton<RulesStartupState>();
        services.AddSingleton(this.store.Object);
        services.AddSingleton(new DocTypeRulesCache(
            new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance))));
        services.AddSingleton(this.languages.Object);
        services.AddSingleton(this.dataTypes.Object);
        services.AddSingleton(new PropertyEditorCollection(new DataEditorCollection(() => [this.editor.Object])));
        services.AddSingleton(this.logger.Object);
        services.AddSingleton(this.rulesLogger.Object);
        return new ConditionalMandatoryValidationService(this.original.Object, services.BuildServiceProvider());
    }

    private void AssertValid(CultureImpact? impact)
    {
        bool answer = this.Service().IsPropertyDataValid(this.content.Object, out IProperty[] invalid, impact);

        Assert.That(answer, Is.True);
        Assert.That(invalid, Is.Empty);
    }

    private void AssertInvalid(CultureImpact impact)
    {
        bool answer = this.Service().IsPropertyDataValid(this.content.Object, out IProperty[] invalid, impact);

        Assert.That(answer, Is.False);
        Assert.That(invalid, Is.EqualTo(new[] { this.text }));
    }

    private void VerifyErrors<T>(Mock<ILogger<T>> log, Times times, string message = "") =>
        log.Verify(
            l => l.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state!.ToString()!.Contains(message)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);

    private sealed record RequiredCheck(object? Value, bool Required, string? RegExp, string? Message, PropertyValidationContext Context);
}
