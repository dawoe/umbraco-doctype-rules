// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Umbraco.Community.DocTypeRules.Core.Persistence;
using Umbraco.Community.DocTypeRules.Core.Rules;
using Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// The default <see cref="IDocTypeRulesStore"/>, over the rules table.
/// </summary>
/// <remarks>
/// The context factory is resolved per call: the pooled factory runs its options action on first resolve, which needs
/// Umbraco's connection string.
/// </remarks>
/// <param name="serviceProvider">The service provider; the context factory is resolved from it at call time only.</param>
/// <param name="serializer">The serializer of the stored JSON.</param>
/// <param name="cache">The cache.</param>
/// <param name="notifier">Announces committed changes.</param>
/// <param name="logger">The logger.</param>
internal sealed class DocTypeRulesStore(
    IServiceProvider serviceProvider,
    RuleSetSerializer serializer,
    DocTypeRulesCache cache,
    IRulesChangeNotifier notifier,
    ILogger<DocTypeRulesStore> logger) : IDocTypeRulesStore
{
    /// <summary>
    /// The number of keys per query, below SQL Server's limit of 2100 parameters.
    /// </summary>
    private const int KeysPerQuery = 1000;

    /// <inheritdoc />
    public async Task<DocTypeRuleSet?> GetAsync(Guid documentTypeKey, CancellationToken ct)
    {
        if (!cache.TryGet(documentTypeKey, out string? json))
        {
            long generation = cache.Generation;
            await using DocTypeRulesDbContext dbContext = await this.CreateContextAsync(ct);
            json = await dbContext.Records
                .AsNoTracking()
                .Where(r => r.DocumentTypeKey == documentTypeKey)
                .Select(r => r.Rules)
                .FirstOrDefaultAsync(ct);
            cache.Set(documentTypeKey, json, generation);
        }

        return json is null ? null : serializer.Deserialize(json, documentTypeKey);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, DocTypeRuleSet>> GetManyAsync(IReadOnlyCollection<Guid> keys, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var result = new Dictionary<Guid, DocTypeRuleSet>();
        var missing = new List<Guid>();
        foreach (Guid key in keys.Distinct())
        {
            if (!cache.TryGet(key, out string? json))
            {
                missing.Add(key);
            }
            else if (json is not null)
            {
                result[key] = serializer.Deserialize(json, key);
            }
        }

        if (missing.Count == 0)
        {
            return result;
        }

        long generation = cache.Generation;
        await using DocTypeRulesDbContext dbContext = await this.CreateContextAsync(ct);
        foreach (Guid[] batch in missing.Chunk(KeysPerQuery))
        {
            Dictionary<Guid, string> rows = await dbContext.Records
                .AsNoTracking()
                .Where(r => batch.Contains(r.DocumentTypeKey))
                .ToDictionaryAsync(r => r.DocumentTypeKey, r => r.Rules, ct);

            foreach (Guid key in batch)
            {
                string? json = rows.GetValueOrDefault(key);
                cache.Set(key, json, generation);
                if (json is not null)
                {
                    result[key] = serializer.Deserialize(json, key);
                }
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, DocTypeRuleSet?>> GetAllAsync(CancellationToken ct)
    {
        await using DocTypeRulesDbContext dbContext = await this.CreateContextAsync(ct);
        List<DocTypeRulesRecord> records = await dbContext.Records.AsNoTracking().ToListAsync(ct);
        return records.ToDictionary(r => r.DocumentTypeKey, r => serializer.TryDeserialize(r.Rules, out DocTypeRuleSet? rules, out _) ? rules : null);
    }

    /// <inheritdoc />
    public async Task SaveAsync(Guid documentTypeKey, DocTypeRuleSet rules, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rules);

        if (rules.IsEmpty)
        {
            await this.DeleteAsync(documentTypeKey, ct);
            return;
        }

        var record = new DocTypeRulesRecord
        {
            DocumentTypeKey = documentTypeKey,
            SchemaVersion = rules.SchemaVersion,
            Rules = serializer.Serialize(rules),
            Updated = DateTime.UtcNow,
        };

        await this.UpsertAsync(record, ct);
        this.Announce(documentTypeKey);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid documentTypeKey, CancellationToken ct)
    {
        int deleted;
        await using (DocTypeRulesDbContext dbContext = await this.CreateContextAsync(ct))
        {
            deleted = await dbContext.Records.Where(r => r.DocumentTypeKey == documentTypeKey).ExecuteDeleteAsync(ct);
        }

        if (deleted > 0)
        {
            this.Announce(documentTypeKey);
        }
    }

    private static Task<int> UpdateAsync(DocTypeRulesDbContext dbContext, DocTypeRulesRecord record, CancellationToken ct) =>
        dbContext.Records
            .Where(r => r.DocumentTypeKey == record.DocumentTypeKey)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.SchemaVersion, record.SchemaVersion)
                    .SetProperty(r => r.Rules, record.Rules)
                    .SetProperty(r => r.Updated, record.Updated),
                ct);

    private async Task UpsertAsync(DocTypeRulesRecord record, CancellationToken ct)
    {
        await using DocTypeRulesDbContext dbContext = await this.CreateContextAsync(ct);
        if (await UpdateAsync(dbContext, record, ct) > 0)
        {
            return;
        }

        dbContext.Records.Add(record);
        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The row was inserted between the update and the insert: update that one instead.
            dbContext.Entry(record).State = EntityState.Detached;
            if (await UpdateAsync(dbContext, record, ct) == 0)
            {
                throw;
            }
        }
    }

    private void Announce(Guid documentTypeKey)
    {
        try
        {
            notifier.Notify(documentTypeKey);
        }
        catch (Exception ex)
        {
            // The change is committed, so the save does not fail; at least this server must not keep the old rules.
            cache.Clear(documentTypeKey);
            logger.LogWarning(ex, "Doctype Rules: announcing the changed rules of document type {DocumentTypeKey} failed. Other servers may keep the old rules until they restart.", documentTypeKey);
        }
    }

    private async Task<DocTypeRulesDbContext> CreateContextAsync(CancellationToken ct) =>
        await serviceProvider.GetRequiredService<IDbContextFactory<DocTypeRulesDbContext>>().CreateDbContextAsync(ct);
}
