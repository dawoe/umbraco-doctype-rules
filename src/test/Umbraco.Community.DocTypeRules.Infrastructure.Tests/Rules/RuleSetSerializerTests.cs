// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Moq;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Rules;

/// <summary>
/// Tests for <see cref="RuleSetSerializer"/>.
/// </summary>
internal sealed class RuleSetSerializerTests
{
    private const string EmptyJson = """{"schemaVersion":1,"document":{},"properties":{},"containers":{}}""";
    private const string PropertyKey = "0f8fad5b-d9cb-469f-a165-70867728950e";

    private Mock<ILogger<RuleSetSerializer>> logger = null!;
    private RuleSetSerializer serializer = null!;

    /// <summary>
    /// Creates the serializer.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.logger = new Mock<ILogger<RuleSetSerializer>>();
        this.serializer = new RuleSetSerializer(this.logger.Object);
    }

    /// <summary>
    /// An empty set has the documented shape and round trips.
    /// </summary>
    [Test]
    public void An_empty_set_round_trips()
    {
        var set = new DocTypeRuleSet();

        string json = this.serializer.Serialize(set);
        DocTypeRuleSet back = this.serializer.Deserialize(json, Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(json, Is.EqualTo(EmptyJson));
            Assert.That(back.SchemaVersion, Is.EqualTo(DocTypeRuleSet.CurrentSchemaVersion));
            Assert.That(back.IsEmpty, Is.True);
            Assert.That(this.serializer.Serialize(back), Is.EqualTo(EmptyJson));
        });
        this.VerifyWarnings(Times.Never());
    }

    /// <summary>
    /// Members this version does not know survive a round trip unchanged.
    /// </summary>
    /// <param name="json">The stored JSON.</param>
    [TestCase("""{"schemaVersion":1,"document":{},"properties":{},"containers":{},"future":{"a":[1,2.50,null,"x"]}}""")]
    [TestCase("""{"schemaVersion":1,"document":{"futureRule":true},"properties":{},"containers":{}}""")]
    [TestCase("""{"schemaVersion":1,"document":{},"properties":{"0f8fad5b-d9cb-469f-a165-70867728950e":{"readOnly":["editor"]}},"containers":{}}""")]
    [TestCase("""{"schemaVersion":1,"document":{},"properties":{},"containers":{"0f8fad5b-d9cb-469f-a165-70867728950e":{"hidden":true}}}""")]
    public void Unknown_members_survive_a_round_trip(string json)
    {
        DocTypeRuleSet set = this.serializer.Deserialize(json, Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(set.IsEmpty, Is.False);
            Assert.That(this.serializer.Serialize(set), Is.EqualTo(json));
        });
    }

    /// <summary>
    /// Property and container keys are written as lowercase GUID strings.
    /// </summary>
    [Test]
    public void Keys_are_written_as_lowercase_guids()
    {
        var set = new DocTypeRuleSet();
        set.Properties[new Guid(PropertyKey.ToUpperInvariant())] = new PropertyRules();

        Assert.That(this.serializer.Serialize(set), Does.Contain($"\"properties\":{{\"{PropertyKey}\":{{}}}}"));
    }

    /// <summary>
    /// Sections without data do not make a set non-empty.
    /// </summary>
    [Test]
    public void A_set_with_only_empty_sections_is_empty()
    {
        var set = new DocTypeRuleSet();
        set.Properties[Guid.NewGuid()] = new PropertyRules();
        set.Containers[Guid.NewGuid()] = new ContainerRules();

        Assert.That(set.IsEmpty, Is.True);
    }

    /// <summary>
    /// Null sections and entries read as empty.
    /// </summary>
    /// <param name="json">The stored JSON.</param>
    [TestCase("""{"document":null,"properties":null,"containers":null}""")]
    [TestCase("""{"properties":{"0f8fad5b-d9cb-469f-a165-70867728950e":null},"containers":{"0f8fad5b-d9cb-469f-a165-70867728950e":null}}""")]
    public void Null_sections_and_entries_read_as_empty(string json)
    {
        DocTypeRuleSet set = this.serializer.Deserialize(json, Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(set.IsEmpty, Is.True);
            Assert.That(this.serializer.Serialize(set), Is.EqualTo(EmptyJson));
        });
    }

    /// <summary>
    /// A value that cannot be read gives an empty set and a warning, not an exception.
    /// </summary>
    /// <param name="json">The stored value.</param>
    [TestCase("{not json")]
    [TestCase("")]
    [TestCase("null")]
    [TestCase("""{"properties":{"not-a-guid":{}}}""")]
    public void A_malformed_value_gives_an_empty_set_and_a_warning(string json)
    {
        DocTypeRuleSet set = this.serializer.Deserialize(json, Guid.NewGuid());

        Assert.That(set.IsEmpty, Is.True);
        this.VerifyWarnings(Times.Once());
    }

    /// <summary>
    /// A caller can tell a value that cannot be read from an empty set.
    /// </summary>
    [Test]
    public void TryDeserialize_tells_a_malformed_value_from_an_empty_set()
    {
        Assert.Multiple(() =>
        {
            Assert.That(this.serializer.TryDeserialize("{not json", out DocTypeRuleSet? malformed, out _), Is.False);
            Assert.That(malformed, Is.Null);
            Assert.That(this.serializer.TryDeserialize("null", out _, out _), Is.False);
            Assert.That(this.serializer.TryDeserialize(EmptyJson, out DocTypeRuleSet? empty, out _), Is.True);
            Assert.That(empty!.IsEmpty, Is.True);
        });
    }

    /// <summary>
    /// The prevent rules survive a round trip as typed members.
    /// </summary>
    [Test]
    public void Prevent_rules_round_trip()
    {
        var set = new DocTypeRuleSet { Document = new DocumentRules { PreventUnpublish = true, PreventDelete = true } };

        string json = this.serializer.Serialize(set);
        DocTypeRuleSet back = this.serializer.Deserialize(json, Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Contain("\"document\":{\"preventUnpublish\":true,\"preventDelete\":true}"));
            Assert.That(back.Document.PreventUnpublish, Is.True);
            Assert.That(back.Document.PreventDelete, Is.True);
            Assert.That(back.Document.Extra, Is.Null);
        });
    }

    /// <summary>
    /// A prevent rule that is off is the same as absent and is not written.
    /// </summary>
    [Test]
    public void A_false_prevent_rule_is_not_written()
    {
        var set = new DocTypeRuleSet { Document = new DocumentRules { PreventUnpublish = false, PreventDelete = false } };

        Assert.That(this.serializer.Serialize(set), Is.EqualTo(EmptyJson));
    }

    /// <summary>
    /// A prevent rule that is on is data; rules that are off are not.
    /// </summary>
    [Test]
    public void A_set_with_only_a_prevent_rule_is_not_empty()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new DocumentRules { PreventUnpublish = true }.IsEmpty, Is.False);
            Assert.That(new DocumentRules { PreventDelete = true }.IsEmpty, Is.False);
            Assert.That(new DocumentRules { PreventUnpublish = false, PreventDelete = false }.IsEmpty, Is.True);
        });
    }

    /// <summary>
    /// The hide rules survive a round trip as typed members.
    /// </summary>
    [Test]
    public void Hide_rules_round_trip()
    {
        var set = new DocTypeRuleSet { Document = new DocumentRules { HidePreview = true, HideLinks = true } };

        string json = this.serializer.Serialize(set);
        DocTypeRuleSet back = this.serializer.Deserialize(json, Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(json, Does.Contain("\"document\":{\"hidePreview\":true,\"hideLinks\":true}"));
            Assert.That(back.Document.HidePreview, Is.True);
            Assert.That(back.Document.HideLinks, Is.True);
            Assert.That(back.Document.Extra, Is.Null);
        });
    }

    /// <summary>
    /// A hide rule that is off is the same as absent and is not written.
    /// </summary>
    [Test]
    public void Hide_rules_that_are_off_are_not_written()
    {
        var set = new DocTypeRuleSet { Document = new DocumentRules { HidePreview = false, HideLinks = false } };

        Assert.That(this.serializer.Serialize(set), Is.EqualTo(EmptyJson));
    }

    /// <summary>
    /// A hide rule that is on is data; rules that are off are not.
    /// </summary>
    [Test]
    public void Hide_rules_make_the_section_not_empty()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new DocumentRules { HidePreview = true }.IsEmpty, Is.False);
            Assert.That(new DocumentRules { HideLinks = true }.IsEmpty, Is.False);
            Assert.That(new DocumentRules { HidePreview = false, HideLinks = false }.IsEmpty, Is.True);
        });
    }

    /// <summary>
    /// A creation restriction survives a round trip as a typed member.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="boundaryCount">The number of boundary document types.</param>
    [TestCase(0, 0)]
    [TestCase(1, 0)]
    [TestCase(2, 2)]
    public void Creation_round_trips(int mode, int boundaryCount)
    {
        List<Guid>? boundaryTypes = boundaryCount == 0 ? null : [.. Enumerable.Range(0, boundaryCount).Select(_ => Guid.NewGuid())];
        var creation = new CreationRestriction { Mode = (CreationMode)mode, BoundaryTypes = boundaryTypes };
        var set = new DocTypeRuleSet { Document = new DocumentRules { Creation = creation } };

        DocTypeRuleSet back = this.serializer.Deserialize(this.serializer.Serialize(set), Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(back.Document.Creation!.Mode, Is.EqualTo((CreationMode)mode));
            Assert.That(back.Document.Creation.BoundaryTypes, Is.EqualTo(boundaryTypes));
            Assert.That(back.Document.Extra, Is.Null);
        });
    }

    /// <summary>
    /// The mode is written as a camel case string, and boundary types that are not set are left out.
    /// </summary>
    [Test]
    public void Creation_is_written_with_camel_case_mode()
    {
        var boundary = new Guid(PropertyKey);
        var under = new CreationRestriction { Mode = CreationMode.OnceUnderAncestor, BoundaryTypes = [boundary] };
        var once = new CreationRestriction { Mode = CreationMode.OnceInCms };

        Assert.Multiple(() =>
        {
            Assert.That(
                this.serializer.Serialize(new DocTypeRuleSet { Document = new DocumentRules { Creation = under } }),
                Does.Contain($"\"document\":{{\"creation\":{{\"mode\":\"onceUnderAncestor\",\"boundaryTypes\":[\"{PropertyKey}\"]}}}}"));
            Assert.That(
                this.serializer.Serialize(new DocTypeRuleSet { Document = new DocumentRules { Creation = once } }),
                Does.Contain("\"document\":{\"creation\":{\"mode\":\"onceInCms\"}}"));
        });
    }

    /// <summary>
    /// Without a restriction the member is not written.
    /// </summary>
    [Test]
    public void No_creation_is_not_written()
    {
        var set = new DocTypeRuleSet { Document = new DocumentRules { Creation = null } };

        Assert.That(this.serializer.Serialize(set), Is.EqualTo(EmptyJson));
    }

    /// <summary>
    /// A restriction is data.
    /// </summary>
    [Test]
    public void Creation_makes_the_section_not_empty()
    {
        var rules = new DocumentRules { Creation = new CreationRestriction { Mode = CreationMode.OnceInCms } };

        Assert.That(rules.IsEmpty, Is.False);
    }

    /// <summary>
    /// A mode that is not one of the three names makes the stored value unreadable, never another mode.
    /// </summary>
    /// <param name="creation">The stored restriction.</param>
    [TestCase("""{"mode":"twiceInCms"}""")]
    [TestCase("""{"mode":1}""")]
    [TestCase("""{"mode":"1"}""")]
    [TestCase("""{"mode":null}""")]
    [TestCase("{}")]
    public void An_unknown_mode_makes_the_row_unreadable(string creation)
    {
        string json = "{\"document\":{\"creation\":" + creation + "}}";

        Assert.Multiple(() =>
        {
            Assert.That(this.serializer.TryDeserialize(json, out DocTypeRuleSet? rules, out _), Is.False);
            Assert.That(rules, Is.Null);
        });
    }

    /// <summary>
    /// The conditions of a property survive a round trip as a typed member.
    /// </summary>
    [Test]
    public void ShowWhen_round_trips()
    {
        const string json = """{"schemaVersion":1,"document":{},"properties":{"0f8fad5b-d9cb-469f-a165-70867728950e":{"showWhen":[{"trigger":"7c9e6679-7425-40de-944b-e07fc1f90ae7","comparison":"equals","value":"abc"}]}},"containers":{}}""";

        DocTypeRuleSet set = this.serializer.Deserialize(json, Guid.NewGuid());

        PropertyRules rules = set.Properties[new Guid(PropertyKey)];
        Assert.Multiple(() =>
        {
            Assert.That(rules.ShowWhen, Has.Count.EqualTo(1));
            Assert.That(rules.ShowWhen![0].Trigger, Is.EqualTo(new Guid("7c9e6679-7425-40de-944b-e07fc1f90ae7")));
            Assert.That(rules.ShowWhen[0].Comparison, Is.EqualTo(ConditionComparison.Equals));
            Assert.That(rules.ShowWhen[0].Value, Is.EqualTo("abc"));
            Assert.That(rules.Extra, Is.Null);
            Assert.That(this.serializer.Serialize(set), Is.EqualTo(json));
        });
    }

    /// <summary>
    /// The conditions that make a property mandatory survive a round trip as a typed member.
    /// </summary>
    [Test]
    public void MandatoryWhen_round_trips()
    {
        const string json = """{"schemaVersion":1,"document":{},"properties":{"0f8fad5b-d9cb-469f-a165-70867728950e":{"mandatoryWhen":[{"trigger":"7c9e6679-7425-40de-944b-e07fc1f90ae7","comparison":"equals","value":"true"}]}},"containers":{}}""";

        DocTypeRuleSet set = this.serializer.Deserialize(json, Guid.NewGuid());

        PropertyRules rules = set.Properties[new Guid(PropertyKey)];
        Assert.Multiple(() =>
        {
            Assert.That(rules.MandatoryWhen, Has.Count.EqualTo(1));
            Assert.That(rules.MandatoryWhen![0].Trigger, Is.EqualTo(new Guid("7c9e6679-7425-40de-944b-e07fc1f90ae7")));
            Assert.That(rules.MandatoryWhen[0].Comparison, Is.EqualTo(ConditionComparison.Equals));
            Assert.That(rules.MandatoryWhen[0].Value, Is.EqualTo("true"));
            Assert.That(rules.Extra, Is.Null);
            Assert.That(rules.IsEmpty, Is.False);
            Assert.That(this.serializer.Serialize(set), Is.EqualTo(json));
        });
    }

    /// <summary>
    /// A user group list is a typed member that survives a round trip and is data.
    /// </summary>
    /// <param name="section">The sections of the stored JSON that hold the list.</param>
    /// <param name="member">The member name.</param>
    [TestCase("properties", "hideForGroups")]
    [TestCase("properties", "readOnlyForGroups")]
    [TestCase("containers", "hideForGroups")]
    public void A_user_group_list_round_trips(string section, string member)
    {
        string entry = $"\"{section}\":{{\"{PropertyKey}\":{{\"{member}\":[\"editor\"]}}}}";
        string json = EmptyJson.Replace($"\"{section}\":{{}}", entry, StringComparison.Ordinal);

        DocTypeRuleSet set = this.serializer.Deserialize(json, Guid.NewGuid());

        var key = new Guid(PropertyKey);
        List<string>? list = (section, member) switch
        {
            ("containers", _) => set.Containers[key].HideForGroups,
            (_, "hideForGroups") => set.Properties[key].HideForGroups,
            _ => set.Properties[key].ReadOnlyForGroups,
        };
        Assert.Multiple(() =>
        {
            Assert.That(list, Is.EqualTo(new[] { "editor" }));
            Assert.That(set.IsEmpty, Is.False);
            Assert.That(this.serializer.Serialize(set), Is.EqualTo(json));
        });
    }

    /// <summary>
    /// A condition is data.
    /// </summary>
    [Test]
    public void ShowWhen_makes_the_section_not_empty()
    {
        var rules = new PropertyRules
        {
            ShowWhen = [new RuleCondition { Trigger = Guid.NewGuid(), Comparison = ConditionComparison.IsEmpty }],
        };

        Assert.That(rules.IsEmpty, Is.False);
    }

    /// <summary>
    /// A condition that cannot be read makes the stored value unreadable, never another condition.
    /// </summary>
    /// <param name="condition">The stored condition.</param>
    [TestCase("""{"trigger":"7c9e6679-7425-40de-944b-e07fc1f90ae7","comparison":"sometimes"}""")]
    [TestCase("""{"trigger":"7c9e6679-7425-40de-944b-e07fc1f90ae7","comparison":0}""")]
    [TestCase("""{"comparison":"equals","value":"abc"}""")]
    public void An_unreadable_condition_makes_the_row_unreadable(string condition)
    {
        string json = "{\"properties\":{\"" + PropertyKey + "\":{\"showWhen\":[" + condition + "]}}}";

        Assert.Multiple(() =>
        {
            Assert.That(this.serializer.TryDeserialize(json, out DocTypeRuleSet? rules, out Exception? error), Is.False);
            Assert.That(rules, Is.Null);
            Assert.That(error, Is.InstanceOf<JsonException>());
        });
    }

    /// <summary>
    /// Lists that are not set are not written, and empty lists are not data.
    /// </summary>
    [Test]
    public void Sections_without_user_group_lists_do_not_write_them()
    {
        var set = new DocTypeRuleSet();
        set.Properties[new Guid(PropertyKey)] = new PropertyRules();
        set.Containers[new Guid(PropertyKey)] = new ContainerRules();

        Assert.Multiple(() =>
        {
            Assert.That(this.serializer.Serialize(set), Does.Not.Contain("ForGroups"));
            Assert.That(new PropertyRules { HideForGroups = [], ReadOnlyForGroups = [] }.IsEmpty, Is.True);
            Assert.That(new ContainerRules { HideForGroups = [] }.IsEmpty, Is.True);
        });
    }

    private void VerifyWarnings(Times times) =>
        this.logger.Verify(
            l => l.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
}
