// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests;

/// <summary>
/// A clock that stands still until a test moves it.
/// </summary>
internal sealed class FakeTimeProvider : TimeProvider
{
    private long ticks;

    /// <inheritdoc />
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <inheritdoc />
    public override long GetTimestamp() => this.ticks;

    /// <summary>
    /// Moves the clock forward.
    /// </summary>
    /// <param name="time">The time that passes.</param>
    public void Advance(TimeSpan time) => this.ticks += time.Ticks;
}
