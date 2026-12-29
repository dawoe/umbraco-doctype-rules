// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Infrastructure.Tests.Mandatory;

/// <summary>
/// A value in a <see cref="TestBlock"/>.
/// </summary>
/// <param name="Alias">The alias of the property.</param>
/// <param name="Value">The value.</param>
/// <param name="Culture">The language, or null for a value without one.</param>
internal sealed record TestBlockValue(string Alias, object? Value, string? Culture = null);
