// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Community.DocTypeRules.Infrastructure.Extensions;

namespace Umbraco.Community.DocTypeRules.Infrastructure;

/// <summary>
/// Composer for the Doctype Rules infrastructure.
/// </summary>
internal sealed class InfrastructureComposer : IComposer
{
    /// <inheritdoc />
    public void Compose(IUmbracoBuilder builder) => builder.AddDocTypeRules();
}
