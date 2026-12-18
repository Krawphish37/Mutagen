using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class AttackData
{
    // ToDo
    // Copy Paste Risk
    [Flags]
    public enum Flag : uint
    {
        IgnoreWeapon = 0x0000_0001,
        BashAttack = 0x0000_0002,
        PowerAttack = 0x0000_0004,
        ChargeAttack = 0x0000_0008,
        RotatingAttack = 0x0000_0010,
        ContinuousAttack = 0x0000_0020,
        OverrideData = 0x8000_0000,
    }

    /// <summary>The form version from which StrikeAngle is stored whole and Unknown is in the file (+D9E560)</summary>
    public const ushort WholeStrikeAngleVersion = 0x174;

    /// <summary>The form version from which ActionPointsMult is stored whole</summary>
    public const ushort WholeActionPointsVersion = 0x119;

    /// <summary>A record's form version; the current layout where none is known (an object read on its own)</summary>
    internal static int Version(ushort? formVersion) => formVersion ?? int.MaxValue;

    /// <summary>
    /// The value the game uses for Unknown below form version 0x174, where the file has none: the attack angle, unless the
    /// attack rotates
    /// </summary>
    internal static float OldUnknown(Flag flags, float attackAngle) => flags.HasFlag(Flag.RotatingAttack) ? 0 : attackAngle;
}

partial class AttackDataBinaryCreateTranslation
{
    public static partial void FillBinaryStrikeAngleCustom(MutagenFrame frame, IAttackData item)
    {
        var old = AttackData.Version(frame.MetaData.FormVersion) < AttackData.WholeStrikeAngleVersion;
        var at = ValuePositionRecorder.Here(frame);
        var value = frame.ReadFloat();
        // Stored as half the angle below form version 0x174
        item.StrikeAngle = old ? value * 2 : value;
        ValuePositionRecorder.Value(frame, nameof(item.StrikeAngle), at, converted: old);
    }

    public static partial void FillBinaryActionPointsMultCustom(MutagenFrame frame, IAttackData item)
    {
        var old = AttackData.Version(frame.MetaData.FormVersion) < AttackData.WholeActionPointsVersion;
        var at = ValuePositionRecorder.Here(frame);
        var value = frame.ReadFloat();
        // Stored as half the value below form version 0x119
        item.ActionPointsMult = old ? value * 2 : value;
        ValuePositionRecorder.Value(frame, nameof(item.ActionPointsMult), at, converted: old);
    }

    public static partial void FillBinaryUnknownCustom(MutagenFrame frame, IAttackData item)
    {
        if (AttackData.Version(frame.MetaData.FormVersion) < AttackData.WholeStrikeAngleVersion)
        {
            // Not in the file: the game takes the attack angle
            item.Unknown = AttackData.OldUnknown(item.Flags, item.AttackAngle);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Filled(nameof(item.Unknown));
            return;
        }
        if (frame.Remaining < 4) return;
        var at = ValuePositionRecorder.Here(frame);
        item.Unknown = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, nameof(item.Unknown), at);
    }
}

partial class AttackDataBinaryWriteTranslation
{
    public static partial void WriteBinaryStrikeAngleCustom(MutagenWriter writer, IAttackDataGetter item)
    {
        var old = AttackData.Version(writer.MetaData.FormVersion) < AttackData.WholeStrikeAngleVersion;
        writer.Write(old ? item.StrikeAngle / 2 : item.StrikeAngle);
    }

    public static partial void WriteBinaryActionPointsMultCustom(MutagenWriter writer, IAttackDataGetter item)
    {
        var old = AttackData.Version(writer.MetaData.FormVersion) < AttackData.WholeActionPointsVersion;
        writer.Write(old ? item.ActionPointsMult / 2 : item.ActionPointsMult);
    }

    public static partial void WriteBinaryUnknownCustom(MutagenWriter writer, IAttackDataGetter item)
    {
        // Not in the file below form version 0x174
        if (AttackData.Version(writer.MetaData.FormVersion) < AttackData.WholeStrikeAngleVersion) return;
        writer.Write(item.Unknown);
    }
}

partial class AttackDataBinaryOverlay
{
    private int Version => AttackData.Version(_package.FormVersion?.FormVersion);

    public partial float GetStrikeAngleCustom(int location)
    {
        if (_structData.Length < location + 4) return default;
        var value = _structData.Slice(location, 4).Float();
        return Version < AttackData.WholeStrikeAngleVersion ? value * 2 : value;
    }

    public partial float GetActionPointsMultCustom(int location)
    {
        if (_structData.Length < location + 4) return default;
        var value = _structData.Slice(location, 4).Float();
        return Version < AttackData.WholeActionPointsVersion ? value * 2 : value;
    }

    public partial float GetUnknownCustom(int location)
    {
        if (Version < AttackData.WholeStrikeAngleVersion) return AttackData.OldUnknown(Flags, AttackAngle);
        return _structData.Length < location + 4 ? default : _structData.Slice(location, 4).Float();
    }
}
