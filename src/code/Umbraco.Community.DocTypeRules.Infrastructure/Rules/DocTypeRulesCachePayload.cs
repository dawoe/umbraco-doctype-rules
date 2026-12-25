// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Infrastructure.Rules;

/// <summary>
/// A rules change sent to every server.
/// </summary>
/// <param name="DocumentTypeKey">The key of the document type whose rules changed.</param>
internal sealed record DocTypeRulesCachePayload(Guid DocumentTypeKey);
