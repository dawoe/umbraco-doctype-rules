// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Services;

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

    /// <summary>
    /// Whether Umbraco is still starting, so that rules that cannot be read are expected.
    /// </summary>
    /// <remarks>
    /// Package migrations can change content before the rules table is created. Umbraco 17.0 runs them at level Run, so
    /// the level alone does not tell. The reason counts during start-up only: after a failed package migration it stays
    /// an upgrade on a site that runs.
    /// </remarks>
    /// <param name="runtimeState">Umbraco's runtime level and the reason for it.</param>
    /// <returns>True while Umbraco starts.</returns>
    public bool IsStarting(IRuntimeState runtimeState) =>
        runtimeState.Level < RuntimeLevel.Run
        || (!this.IsStarted
            && runtimeState.Reason is RuntimeLevelReason.UpgradeMigrations or RuntimeLevelReason.UpgradePackageMigrations);
}
