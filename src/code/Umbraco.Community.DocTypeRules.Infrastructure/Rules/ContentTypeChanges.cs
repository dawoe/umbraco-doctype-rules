// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Counts the changes of content types and data types on this server, as <see cref="DocTypeRulesCache.Generation"/>
/// counts those of the rules, so that what is derived from a document type can be kept until one changes.
/// </summary>
internal sealed class ContentTypeChanges
{
    private long generation;

    /// <summary>
    /// Gets the number of changes so far. Take it before reading a document type.
    /// </summary>
    public long Generation => Interlocked.Read(ref this.generation);

    /// <summary>
    /// Counts a change.
    /// </summary>
    public void Count() => Interlocked.Increment(ref this.generation);
}
