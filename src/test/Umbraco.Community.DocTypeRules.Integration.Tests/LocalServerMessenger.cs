// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Sync;
using Umbraco.Cms.Infrastructure.Sync;

namespace Umbraco.Community.DocTypeRules.Integration.Tests;

/// <summary>
/// A server messenger that delivers cache refresher messages to this server only. The integration test base registers
/// one that delivers nothing.
/// </summary>
/// <param name="jsonSerializer">The JSON serializer of the payloads.</param>
internal sealed class LocalServerMessenger(IJsonSerializer jsonSerializer) : ServerMessengerBase(false, jsonSerializer)
{
    /// <inheritdoc />
    public override void Sync()
    {
    }

    /// <inheritdoc />
    public override void SendMessages()
    {
    }

    /// <inheritdoc />
    protected override void DeliverRemote(ICacheRefresher refresher, MessageType messageType, IEnumerable<object>? ids = null, string? json = null)
    {
    }
}
