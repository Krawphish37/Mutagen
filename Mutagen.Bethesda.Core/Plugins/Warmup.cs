using Loqui;
using Mutagen.Bethesda.Plugins.Cache.Internals;
using Mutagen.Bethesda.Plugins.Records.Mapping;

namespace Mutagen.Bethesda.Plugins;

/// <summary>
/// A static class to house initialization warmup logic
/// </summary>
public static class Warmup
{
    private static object _lock = new();
    private static bool _warmedUp = false;
    // Set when the work below has finished, so that later calls don't take the lock
    private static volatile bool _done;

    private static List<GameCategory> _registrations = new();

    /// <summary>
    /// Will initialize internal registrations.<br/>
    /// Not required to call, but can be used to warm up ahead of time.
    /// </summary>
    /// <remarks>
    /// The work is done under a lock, and it starts the classes it warms up. A class it starts must not call this
    /// from its own static constructor: a thread in that constructor would wait for the lock while the thread
    /// holding the lock waits for the constructor (see GetterTypeMapping).
    /// </remarks>
    public static IReadOnlyList<GameCategory> Init()
    {
        if (_done) return _registrations;
        lock (_lock)
        {
            if (_warmedUp) return _registrations;
            _warmedUp = true;
            
            List<IProtocolRegistration> protocols = new()
            {
                new ProtocolDefinition_Bethesda(),
                new ProtocolDefinition_Pex()
            };

            foreach (var module in GameRuntime.Modules)
            {
                protocols.Add(module.Protocol);
                _registrations.Add(module.Category);
            }
            
            Initialization.SpinUp(protocols.ToArray());
            GetterTypeMapping.Warmup();
            MetaInterfaceMapping.Warmup();
            OverrideMaskRegistrations.Warmup();
            _done = true;
            
            return _registrations;
        }
    }
}
