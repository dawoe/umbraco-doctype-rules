// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.BackOffice.Models;

/// <summary>
/// Something in a set of rules that is accepted but probably not intended.
/// </summary>
internal sealed class RuleWarningModel
{
    /// <summary>
    /// Gets or sets the code of the warning.
    /// </summary>
    public required string Code { get; set; }

    /// <summary>
    /// Gets or sets the message.
    /// </summary>
    public required string Message { get; set; }

    /// <summary>
    /// Gets or sets the property the warning is about, if it is about one.
    /// </summary>
    public Guid? PropertyKey { get; set; }

    /// <summary>
    /// Gets or sets the tab or group the warning is about, if it is about one.
    /// </summary>
    public Guid? ContainerKey { get; set; }
}
