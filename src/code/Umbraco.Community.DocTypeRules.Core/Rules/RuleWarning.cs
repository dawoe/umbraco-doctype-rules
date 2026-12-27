// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Rules;

/// <summary>
/// Something in a set of rules that is accepted but probably not intended.
/// </summary>
/// <param name="Code">The code of the warning.</param>
/// <param name="Message">The message.</param>
/// <param name="PropertyKey">The property the warning is about, if it is about one.</param>
/// <param name="ContainerKey">The tab or group the warning is about, if it is about one.</param>
internal sealed record RuleWarning(string Code, string Message, Guid? PropertyKey = null, Guid? ContainerKey = null);
