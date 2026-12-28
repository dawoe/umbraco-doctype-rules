// Copyright (c) Dave Woestenborghs and contributors. Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Umbraco.Community.DocTypeRules.Core.Conditions;

/// <summary>
/// Finds properties whose conditions depend on each other, which would hide each other.
/// </summary>
internal static class ShowWhenCycles
{
    /// <summary>
    /// Finds a cycle that can be reached from some properties.
    /// </summary>
    /// <param name="from">The keys of the properties to start at.</param>
    /// <param name="edges">The keys of the triggers of each property that has a condition.</param>
    /// <returns>The keys of the first cycle found, its start repeated at the end; null without one.</returns>
    public static IReadOnlyList<Guid>? Find(IEnumerable<Guid> from, IReadOnlyDictionary<Guid, IReadOnlyList<Guid>> edges)
    {
        var path = new List<Guid>();
        var done = new HashSet<Guid>();

        IReadOnlyList<Guid>? Follow(Guid key)
        {
            int start = path.IndexOf(key);
            if (start >= 0)
            {
                return [.. path.Skip(start), key];
            }

            if (done.Contains(key))
            {
                return null;
            }

            path.Add(key);
            foreach (Guid trigger in edges.GetValueOrDefault(key) ?? [])
            {
                if (Follow(trigger) is { } cycle)
                {
                    return cycle;
                }
            }

            path.RemoveAt(path.Count - 1);
            done.Add(key);
            return null;
        }

        foreach (Guid key in from)
        {
            if (Follow(key) is { } cycle)
            {
                return cycle;
            }
        }

        return null;
    }
}
