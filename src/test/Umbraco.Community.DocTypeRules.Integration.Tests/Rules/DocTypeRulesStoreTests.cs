// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Umbraco.Cms.Core.Cache;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;
using Umbraco.Community.DocTypeRules.Infrastructure.Rules;
using Umbraco.Community.DocTypeRules.Integration.Tests.Persistence;

namespace Umbraco.Community.DocTypeRules.Integration.Tests.Rules;

/// <summary>
/// Tests <see cref="DocTypeRulesStore"/> against a real database.
/// </summary>
/// <param name="database">The database to run on.</param>
internal sealed class DocTypeRulesStoreTests(RulesDatabase database) : RulesDatabaseFixture(database)
{
    private TestContextFactory factory = null!;
    private FakeNotifier notifier = null!;
    private DocTypeRulesCache cache = null!;
    private DocTypeRulesStore store = null!;

    /// <summary>
    /// Builds a store with an empty cache.
    /// </summary>
    [SetUp]
    public void SetUp()
    {
        this.cache = new DocTypeRulesCache(
            new AppCaches(new ObjectCacheAppCache(), NoAppCache.Instance, new IsolatedCaches(_ => NoAppCache.Instance)));
        this.notifier = new FakeNotifier(this.cache);
        this.factory = new TestContextFactory(() => this.CreateContext());
        this.store = this.CreateStore(this.factory, this.notifier);
    }

    /// <summary>
    /// A document type without a row has no rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_returns_null_without_a_row()
    {
        Assert.That(await this.store.GetAsync(Guid.NewGuid(), CancellationToken.None), Is.Null);
    }

    /// <summary>
    /// Saved rules are read back, and the row carries the moment of the change in UTC.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_then_get_returns_the_set_and_stamps_the_row()
    {
        var key = Guid.NewGuid();

        await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);
        DocTypeRuleSet? read = await this.store.GetAsync(key, CancellationToken.None);

        DocTypeRulesRecord record = (await this.RecordsAsync(key)).Single();
        Assert.Multiple(() =>
        {
            Assert.That(Marker(read), Is.EqualTo("one"));
            Assert.That(record.SchemaVersion, Is.EqualTo(DocTypeRuleSet.CurrentSchemaVersion));
            Assert.That(record.Updated, Is.EqualTo(DateTime.UtcNow).Within(TimeSpan.FromMinutes(1)));
            Assert.That(record.Updated.Kind, Is.EqualTo(DateTimeKind.Utc));
        });
    }

    /// <summary>
    /// Saving again replaces the rules in the one row.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_twice_keeps_one_row()
    {
        var key = Guid.NewGuid();

        await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);
        await this.store.SaveAsync(key, Rules("two"), CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(await this.RecordsAsync(key), Has.Count.EqualTo(1));
            Assert.That(Marker(await this.store.GetAsync(key, CancellationToken.None)), Is.EqualTo("two"));
        });
    }

    /// <summary>
    /// Saving an empty set removes the row and announces the change.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Saving_an_empty_set_deletes_the_row()
    {
        var key = Guid.NewGuid();
        await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);
        Assert.That(await this.RecordsAsync(key), Has.Count.EqualTo(1));

        await this.store.SaveAsync(key, new DocTypeRuleSet(), CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(await this.RecordsAsync(key), Is.Empty);
            Assert.That(await this.store.GetAsync(key, CancellationToken.None), Is.Null);
            Assert.That(this.notifier.Keys, Is.EqualTo(new[] { key, key }));
        });
    }

    /// <summary>
    /// Deleting removes the row.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Delete_removes_the_row()
    {
        var key = Guid.NewGuid();
        await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);
        Assert.That(await this.RecordsAsync(key), Has.Count.EqualTo(1));

        await this.store.DeleteAsync(key, CancellationToken.None);

        Assert.That(await this.RecordsAsync(key), Is.Empty);
    }

    /// <summary>
    /// Removing the rules of a document type that has none is not a change, so nothing is announced.
    /// </summary>
    /// <param name="emptySave">Whether the removal is a save of an empty set rather than a delete.</param>
    /// <returns>A task.</returns>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Removing_without_a_row_announces_nothing(bool emptySave)
    {
        var key = Guid.NewGuid();

        await (emptySave
            ? this.store.SaveAsync(key, new DocTypeRuleSet(), CancellationToken.None)
            : this.store.DeleteAsync(key, CancellationToken.None));

        Assert.That(this.notifier.Keys, Is.Empty);
    }

    /// <summary>
    /// Two saves of a new document type started together both complete and leave one row.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Saves_started_together_leave_one_row()
    {
        var key = Guid.NewGuid();
        using var start = new Barrier(2);
        Task Save(string marker) => Task.Run(async () =>
        {
            start.SignalAndWait();
            await this.store.SaveAsync(key, Rules(marker), CancellationToken.None);
        });

        await Task.WhenAll(Save("one"), Save("two"));

        Assert.That(await this.RecordsAsync(key), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// When another server inserts the row between the update and the insert, the save updates that row instead.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Save_updates_the_row_another_server_inserted_first()
    {
        var key = Guid.NewGuid();
        var racing = new TestContextFactory(() => this.CreateContext(new InsertFirstInterceptor(() => this.InsertAsync(key))));
        DocTypeRulesStore racingStore = this.CreateStore(racing, this.notifier);

        await racingStore.SaveAsync(key, Rules("mine"), CancellationToken.None);

        Assert.Multiple(async () =>
        {
            Assert.That(await this.RecordsAsync(key), Has.Count.EqualTo(1));
            Assert.That(Marker(await racingStore.GetAsync(key, CancellationToken.None)), Is.EqualTo("mine"));
        });
    }

    /// <summary>
    /// More keys than SQL Server accepts as parameters are read, and only the stored ones are returned.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_many_reads_any_number_of_keys()
    {
        Guid[] keys = [.. Enumerable.Range(0, 2500).Select(_ => Guid.NewGuid())];
        Guid[] stored = [keys[0], keys[1200], keys[2499]];
        foreach (Guid key in stored)
        {
            await this.store.SaveAsync(key, Rules(key.ToString()), CancellationToken.None);
        }

        IReadOnlyDictionary<Guid, DocTypeRuleSet> many = await this.store.GetManyAsync(keys, CancellationToken.None);
        int reads = this.factory.Created;
        IReadOnlyDictionary<Guid, DocTypeRuleSet> again = await this.store.GetManyAsync(keys, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(many.Keys, Is.EquivalentTo(stored));
            Assert.That(many.All(pair => Marker(pair.Value) == pair.Key.ToString()), Is.True);
            Assert.That(again.Keys, Is.EquivalentTo(stored));
            Assert.That(this.factory.Created, Is.EqualTo(reads), "The second call is served from the cache.");
        });
    }

    /// <summary>
    /// Rules, and their absence, are read from the database once.
    /// </summary>
    /// <param name="stored">Whether the document type has rules.</param>
    /// <returns>A task.</returns>
    [TestCase(true)]
    [TestCase(false)]
    public async Task Get_reads_the_database_once(bool stored)
    {
        var key = Guid.NewGuid();
        if (stored)
        {
            await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);
        }

        int before = this.factory.Created;
        DocTypeRuleSet? first = await this.store.GetAsync(key, CancellationToken.None);
        DocTypeRuleSet? second = await this.store.GetAsync(key, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(this.factory.Created - before, Is.EqualTo(1));
            Assert.That(second is not null, Is.EqualTo(stored));
            Assert.That(stored && ReferenceEquals(first, second), Is.False, "A caller cannot change what another one gets.");
        });
    }

    /// <summary>
    /// After a save the next read goes to the database again.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_reads_again_after_a_save()
    {
        var key = Guid.NewGuid();
        Assert.That(await this.store.GetAsync(key, CancellationToken.None), Is.Null);

        await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);

        Assert.That(Marker(await this.store.GetAsync(key, CancellationToken.None)), Is.EqualTo("one"));
    }

    /// <summary>
    /// After a delete the next read goes to the database again.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Get_reads_again_after_a_delete()
    {
        var key = Guid.NewGuid();
        await this.store.SaveAsync(key, Rules("one"), CancellationToken.None);
        Assert.That(await this.store.GetAsync(key, CancellationToken.None), Is.Not.Null);

        await this.store.DeleteAsync(key, CancellationToken.None);

        Assert.That(await this.store.GetAsync(key, CancellationToken.None), Is.Null);
    }

    /// <summary>
    /// A failing announcement does not fail the committed save, and this server does not keep stale rules.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task A_failing_announcement_still_clears_this_servers_cache()
    {
        var key = Guid.NewGuid();
        DocTypeRulesStore failing = this.CreateStore(this.factory, new FailingNotifier());
        Assert.That(await failing.GetAsync(key, CancellationToken.None), Is.Null);

        await failing.SaveAsync(key, Rules("one"), CancellationToken.None);

        Assert.That(Marker(await failing.GetAsync(key, CancellationToken.None)), Is.EqualTo("one"));
    }

    /// <summary>
    /// Every stored set is returned, read from the database on every call. A row that cannot be read is an empty set.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task GetAll_returns_every_stored_set()
    {
        await using (DocTypeRulesDbContext dbContext = this.CreateContext())
        {
            await dbContext.Records.ExecuteDeleteAsync();
        }

        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var unreadable = Guid.NewGuid();
        await this.store.SaveAsync(first, Rules("one"), CancellationToken.None);
        await this.store.SaveAsync(second, Rules("two"), CancellationToken.None);
        await this.InsertAsync(unreadable, "not json");

        IReadOnlyDictionary<Guid, DocTypeRuleSet> all = await this.store.GetAllAsync(CancellationToken.None);
        int reads = this.factory.Created;
        await this.store.GetAllAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(all.Keys, Is.EquivalentTo(new[] { first, second, unreadable }));
            Assert.That(Marker(all[first]), Is.EqualTo("one"));
            Assert.That(Marker(all[second]), Is.EqualTo("two"));
            Assert.That(all[unreadable].IsEmpty, Is.True);
            Assert.That(this.factory.Created, Is.EqualTo(reads + 1), "The answer is not cached.");
        });
    }

    private static DocTypeRuleSet Rules(string marker) =>
        new() { Extra = new() { ["marker"] = System.Text.Json.JsonSerializer.SerializeToElement(marker) } };

    private static string? Marker(DocTypeRuleSet? rules) => rules?.Extra?["marker"].GetString();

    private DocTypeRulesStore CreateStore(IDbContextFactory<DocTypeRulesDbContext> contextFactory, IRulesChangeNotifier changeNotifier) =>
        new(
            new ServiceCollection().AddSingleton(contextFactory).BuildServiceProvider(),
            new RuleSetSerializer(NullLogger<RuleSetSerializer>.Instance),
            this.cache,
            changeNotifier,
            NullLogger<DocTypeRulesStore>.Instance);

    private DocTypeRulesDbContext CreateContext(IInterceptor interceptor)
    {
        var options = new DbContextOptionsBuilder<DocTypeRulesDbContext>();
        this.Provider.ConfigureDbContext(options, this.ConnectionString);
        options.AddInterceptors(interceptor);
        return new DocTypeRulesDbContext(options.Options);
    }

    private async Task InsertAsync(Guid key, string rules = "{}")
    {
        await using DocTypeRulesDbContext dbContext = this.CreateContext();
        dbContext.Records.Add(new DocTypeRulesRecord { DocumentTypeKey = key, SchemaVersion = 1, Rules = rules, Updated = DateTime.UtcNow });
        await dbContext.SaveChangesAsync();
    }

    private async Task<List<DocTypeRulesRecord>> RecordsAsync(Guid key)
    {
        await using DocTypeRulesDbContext dbContext = this.CreateContext();
        return await dbContext.Records.AsNoTracking().Where(r => r.DocumentTypeKey == key).ToListAsync();
    }

    private sealed class TestContextFactory(Func<DocTypeRulesDbContext> create) : IDbContextFactory<DocTypeRulesDbContext>
    {
        private int created;

        public int Created => this.created;

        public DocTypeRulesDbContext CreateDbContext()
        {
            Interlocked.Increment(ref this.created);
            return create();
        }
    }

    /// <summary>
    /// Does on this server what the cache refresher does on every server.
    /// </summary>
    private sealed class FakeNotifier(DocTypeRulesCache cache) : IRulesChangeNotifier
    {
        public List<Guid> Keys { get; } = [];

        public void Notify(Guid documentTypeKey)
        {
            lock (this.Keys)
            {
                this.Keys.Add(documentTypeKey);
            }

            cache.Clear(documentTypeKey);
        }
    }

    private sealed class FailingNotifier : IRulesChangeNotifier
    {
        public void Notify(Guid documentTypeKey) => throw new InvalidOperationException("boom");
    }

    /// <summary>
    /// Runs an action once, right before the first save of changes.
    /// </summary>
    private sealed class InsertFirstInterceptor(Func<Task> insert) : SaveChangesInterceptor
    {
        private bool fired;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!this.fired)
            {
                this.fired = true;
                await insert();
            }

            return result;
        }
    }
}
