// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Persistence;

/// <summary>
/// Database names of the package.
/// </summary>
public static class PersistenceConstants
{
    /// <summary>
    /// The table with the rules per document type.
    /// </summary>
    public const string TableName = "docTypeRules";

    /// <summary>
    /// The EF Core migrations history table of the package, separate from those of Umbraco and other packages.
    /// </summary>
    public const string MigrationsHistoryTable = "__docTypeRulesMigrations";
}
