// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Community.DocTypeRules.Core.Creation;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Creation;

/// <summary>
/// The <see cref="IMovingPageAccessor"/> of a host without the Management API: no page is ever moving.
/// </summary>
internal sealed class NoMovingPageAccessor : IMovingPageAccessor
{
    /// <inheritdoc />
    public Guid? MovingPageKey => null;
}
