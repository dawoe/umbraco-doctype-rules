// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Infrastructure.Mandatory;

/// <summary>
/// Remembers that <see cref="ConditionalMandatoryValidationService"/> was created. That happens when it is resolved, also by
/// a decorator around it, and not when another registration took its place.
/// </summary>
internal sealed class MandatoryEnforcement
{
    private volatile bool created;

    /// <summary>
    /// Gets a value indicating whether the validation with the rules was created.
    /// </summary>
    public bool IsCreated => this.created;

    /// <summary>
    /// Records that the validation with the rules was created.
    /// </summary>
    public void MarkCreated() => this.created = true;
}
