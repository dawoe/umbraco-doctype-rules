// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Protection;

/// <summary>
/// What the protection decision needs to know about a page.
/// </summary>
/// <param name="Name">The name of the page.</param>
/// <param name="DocumentTypeKey">The key of its document type.</param>
/// <param name="DocumentTypeName">The name of its document type.</param>
/// <param name="Path">Its path in the content tree.</param>
/// <param name="Published">Whether it is published. A page in the recycle bin keeps this state.</param>
/// <param name="Trashed">Whether it is in the recycle bin.</param>
internal sealed record PageInfo(string Name, Guid DocumentTypeKey, string DocumentTypeName, string Path, bool Published, bool Trashed);
