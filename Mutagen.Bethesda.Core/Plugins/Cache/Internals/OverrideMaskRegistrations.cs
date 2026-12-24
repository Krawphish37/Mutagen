using Loqui;
using Mutagen.Bethesda.Plugins.Records;

namespace Mutagen.Bethesda.Plugins.Cache.Internals;

internal interface IOverrideMaskRegistration
{
    IEnumerable<(ILoquiRegistration, object)> Masks { get; }

    /// <summary>
    /// What an override leaves behind because it belongs to the plugin the record comes from, and a record keeps that stays in
    /// its plugin while the plugin is split over several files. Not what a save works out for the file it writes (OffsetData)
    /// </summary>
    IEnumerable<(ILoquiRegistration, object)> OwnPluginMasks => [];
}
    
internal static class OverrideMaskRegistrations
{
    private static readonly Dictionary<Type, object> AddAsOverrideMasks = new();
    private static readonly Dictionary<Type, object> OwnPluginMasks = new();

    static OverrideMaskRegistrations()
    {
        foreach (var module in GameRuntime.Modules)
        {
            var registration = module.CreateOverrideMaskRegistration();
            foreach (var maskMap in registration.Masks)
            {
                AddAsOverrideMasks.Add(maskMap.Item1.ClassType, maskMap.Item2);
                AddAsOverrideMasks.Add(maskMap.Item1.GetterType, maskMap.Item2);
                AddAsOverrideMasks.Add(maskMap.Item1.SetterType, maskMap.Item2);
            }
            foreach (var maskMap in registration.OwnPluginMasks)
            {
                OwnPluginMasks.Add(maskMap.Item1.ClassType, maskMap.Item2);
            }
        }
    }

    public static object? Get<TMajor>()
        where TMajor : IMajorRecordGetter
    {
        return AddAsOverrideMasks.GetValueOrDefault(typeof(TMajor));
    }

    public static object? Get(Type type)
    {
        return AddAsOverrideMasks.GetValueOrDefault(type);
    }

    /// <summary>The mask of what an override of the type leaves behind, but a record keeps that stays in its own plugin</summary>
    /// <param name="classType">The record's class</param>
    public static object? GetOwnPlugin(Type classType)
    {
        return OwnPluginMasks.GetValueOrDefault(classType);
    }

    public static void Warmup()
    {
        // Nothing to do
    }
}