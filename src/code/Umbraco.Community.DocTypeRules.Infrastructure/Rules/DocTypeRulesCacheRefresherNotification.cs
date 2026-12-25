// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Cache;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Sync;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// Published on every server after the rules cache refresher ran.
/// </summary>
/// <param name="messageObject">The refresher payloads.</param>
/// <param name="messageType">The message type.</param>
internal sealed class DocTypeRulesCacheRefresherNotification(object messageObject, MessageType messageType)
    : CacheRefresherNotification(messageObject, messageType);
