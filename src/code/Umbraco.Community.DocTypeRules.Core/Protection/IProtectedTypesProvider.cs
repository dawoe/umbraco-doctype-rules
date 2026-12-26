// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Protection;

/// <summary>
/// Answers which document types have a protection rule. The answer is cached until the rules change.
/// </summary>
internal interface IProtectedTypesProvider
{
    /// <summary>
    /// Gets the document types that have a protection rule.
    /// </summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The protected document types.</returns>
    Task<ProtectedTypes> GetAsync(CancellationToken ct);
}
