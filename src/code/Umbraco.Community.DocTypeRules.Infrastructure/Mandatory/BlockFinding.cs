// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// An empty property in a block that a rule makes mandatory.
/// </summary>
/// <param name="JsonPath">The path of the value inside the block value, as Umbraco's own validation writes it.</param>
/// <param name="Results">What Umbraco says about the empty value.</param>
internal sealed record BlockFinding(string JsonPath, IReadOnlyList<ValidationResult> Results);
