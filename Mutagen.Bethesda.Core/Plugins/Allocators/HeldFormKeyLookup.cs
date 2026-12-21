using System.Collections.Concurrent;
using System.Reflection;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Allocators;

/// <summary>
/// Answers whether any record in a mod, nested ones included, holds a FormKey. A group whose records hold no other
/// records is asked through its cache; only the others (cells, worldspaces, topics, quests) are walked.
/// </summary>
internal static class HeldFormKeyLookup
{
    private sealed record GroupProperty(PropertyInfo Property, bool HoldsNested);

    private static readonly ConcurrentDictionary<Type, GroupProperty[]> _groups = new();
    private static readonly ConcurrentDictionary<Assembly, Type[]> _containers = new();

    /// <param name="mod">Mod to look in</param>
    /// <param name="formKey">FormKey to look for</param>
    /// <param name="trustCaches">False when a record may sit in a group's cache under a FormKey it no longer has</param>
    public static bool IsHeld(IMod mod, FormKey formKey, bool trustCaches)
    {
        if (!trustCaches) return Walk(mod, formKey);
        foreach (var group in _groups.GetOrAdd(mod.GetType(), GetGroups))
        {
            switch (group.Property.GetValue(mod))
            {
                case IGroupGetter records:
                    if (records.Count == 0) continue;
                    if (records.ContainsKey(formKey)) return true;
                    if (group.HoldsNested && Walk((IMajorRecordGetterEnumerable)records, formKey)) return true;
                    break;
                case IMajorRecordGetterEnumerable list:
                    if (Walk(list, formKey)) return true;
                    break;
            }
        }
        return false;
    }

    private static bool Walk(IMajorRecordGetterEnumerable records, FormKey formKey)
    {
        foreach (var record in records.EnumerateMajorRecords())
        {
            if (record.FormKey == formKey) return true;
        }
        return false;
    }

    private static GroupProperty[] GetGroups(Type modType)
    {
        return modType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(x => typeof(IGroupCommonGetter).IsAssignableFrom(x.PropertyType))
            .Select(x => new GroupProperty(x, HoldsNested(x.PropertyType)))
            .ToArray();
    }

    private static bool HoldsNested(Type groupType)
    {
        var recordType = groupType.GetInterfaces()
            .First(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IGroupCommonGetter<>))
            .GetGenericArguments()[0];
        return _containers.GetOrAdd(recordType.Assembly, GetContainers).Any(recordType.IsAssignableFrom);
    }

    // The record classes generated with their own walk over nested records; the others inherit MajorRecord's empty one
    private static Type[] GetContainers(Assembly assembly)
    {
        const string walk = nameof(IMajorRecordGetterEnumerable) + "." + nameof(IMajorRecordGetterEnumerable.EnumerateMajorRecords);
        return assembly.GetTypes()
            .Where(x => x.IsSubclassOf(typeof(MajorRecord))
                && x.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Any(m => m.Name.EndsWith(walk, StringComparison.Ordinal)))
            .ToArray();
    }
}
