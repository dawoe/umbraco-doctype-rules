// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Persistence;

/// <summary>
/// Remembers that Umbraco finished its own start-up at runtime level <see cref="RuntimeLevel.Run"/>, package migrations
/// included, so that the rules table has to be there.
/// </summary>
internal sealed class RulesStartupState
{
    private volatile bool started;

    /// <summary>
    /// Gets a value indicating whether the site runs.
    /// </summary>
    public bool IsStarted => this.started;

    /// <summary>
    /// Records that the site runs. It does not go back.
    /// </summary>
    public void MarkStarted() => this.started = true;
}
