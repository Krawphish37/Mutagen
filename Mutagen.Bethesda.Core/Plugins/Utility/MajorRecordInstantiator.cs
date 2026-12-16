using Loqui;
using Mutagen.Bethesda.Plugins.Internals;
using Mutagen.Bethesda.Plugins.Records;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Mutagen.Bethesda.Plugins.Utility;

/// <summary>
/// A static class encapsulating the job of creating a new Major Record in a generic context
/// </summary>
/// <typeparam name="TMajor">
/// Type of Major Record to instantiate.  Can be the direct class, or one of its interfaces.
/// </typeparam>
public static class MajorRecordInstantiator<TMajor>
    where TMajor : IMajorRecordGetter
{
    /// <summary>
    /// Function to call to retrieve a new Major Record of type T.<br />
    /// If T's class is abstract, the function throws an <see cref="InvalidOperationException"/> when called
    /// </summary>
    public static readonly Func<FormKey, GameRelease, TMajor> Activator;

    static MajorRecordInstantiator()
    {
        Warmup.Init();
        if (LoquiRegistration.TryGetRegister(typeof(TMajor), out var regis)
            && regis.ClassType.IsAbstract)
        {
            // The registration of an abstract record has no instantiator. Throwing here would poison
            // this type initializer for the rest of the process, so defer the error until someone
            // actually tries to construct one
            var classType = regis.ClassType;
            Activator = (_, _) => throw MajorRecordInstantiator.AbstractRecordException(classType);
            return;
        }

        var instantiator = RegistrationCapability.Get<IMajorRecordInstantiator, TMajor>();
        Activator = (formKey, release) => (TMajor)instantiator.Instantiate(formKey, release);
    }
}
    
/// <summary>
/// A static class encapsulating the job of creating a new Major Record in a generic context
/// </summary>
public static class MajorRecordInstantiator
{
    /// <summary>
    /// Function to call to retrieve a new Major Record of type T
    /// </summary>
    public static IMajorRecord Activator(FormKey formKey, GameRelease release, Type recordType)
    {
        Warmup.Init();
        if (LoquiRegistration.TryGetRegister(recordType, out var regis))
        {
            ThrowIfAbstract(regis.ClassType);
        }

        return RegistrationCapability.Get<IMajorRecordInstantiator>(recordType).Instantiate(formKey, release);
    }

    /// <summary>
    /// Throws an exception if the given record type is abstract, and so cannot be instantiated
    /// </summary>
    /// <param name="recordType">Class type of the record to check</param>
    /// <exception cref="InvalidOperationException">If the record type is abstract</exception>
    internal static void ThrowIfAbstract(Type recordType)
    {
        if (recordType.IsAbstract)
        {
            throw AbstractRecordException(recordType);
        }
    }

    internal static InvalidOperationException AbstractRecordException(Type recordType)
    {
        var concrete = GetConcreteSubtypes(recordType);
        var example = concrete.Count > 0 ? concrete[0] : "SubType";
        var message = $"Cannot create a new {recordType.Name} because it is an abstract record type. "
            + $"Construct a concrete subtype instead and add it to the group, for example: group.Add(new {example}(mod)).";
        if (concrete.Count > 0)
        {
            message += $" Concrete subtypes: {string.Join(", ", concrete)}";
        }
        return new InvalidOperationException(message);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Only used to list subtypes in an error message")]
    private static IReadOnlyList<string> GetConcreteSubtypes(Type recordType)
    {
        Type?[] types;
        try
        {
            types = recordType.Assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types;
        }

        return types
            .Where(t => t != null
                && t.IsPublic
                && !t.IsAbstract
                && t.IsSubclassOf(recordType)
                && LoquiRegistration.TryGetRegister(t, out _))
            .Select(t => t!.Name)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToArray();
    }
}
