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

    /// <summary>The form version from which HitCone is stored whole and StrikeAngle is in the file (+D9E560)</summary>
    public const ushort StrikeAngleVersion = 0x174;

    /// <summary>The form version from which ActionPointsMult is stored whole</summary>
    public const ushort WholeActionPointsVersion = 0x119;

    /// <summary>A record's form version; the current layout where none is known (an object read on its own)</summary>
    internal static int Version(ushort? formVersion) => formVersion ?? int.MaxValue;

    /// <summary>
    /// The strike angle the game uses below form version 0x174, where the file has none: the attack angle, unless the
    /// attack rotates
    /// </summary>
    internal static float OldStrikeAngle(Flag flags, float attackAngle) => flags.HasFlag(Flag.RotatingAttack) ? 0 : attackAngle;
}

partial class AttackDataBinaryCreateTranslation
{
    public static partial void FillBinaryHitConeCustom(MutagenFrame frame, IAttackData item)
    {
        var old = AttackData.Version(frame.MetaData.FormVersion) < AttackData.StrikeAngleVersion;
        var at = ValuePositionRecorder.Here(frame);
        var value = frame.ReadFloat();
        // Stored as half the angle below form version 0x174
        item.HitCone = old ? value * 2 : value;
        ValuePositionRecorder.Value(frame, nameof(item.HitCone), at, converted: old);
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

    public static partial void FillBinaryStrikeAngleCustom(MutagenFrame frame, IAttackData item)
    {
        if (AttackData.Version(frame.MetaData.FormVersion) < AttackData.StrikeAngleVersion)
        {
            // Not in the file: the game takes the attack angle
            item.StrikeAngle = AttackData.OldStrikeAngle(item.Flags, item.AttackAngle);
            if (ValuePositionRecorder.On) ValuePositionRecorder.Filled(nameof(item.StrikeAngle));
            return;
        }
        if (frame.Remaining < 4) return;
        var at = ValuePositionRecorder.Here(frame);
        item.StrikeAngle = frame.ReadFloat();
        ValuePositionRecorder.Value(frame, nameof(item.StrikeAngle), at);
    }
}

partial class AttackDataBinaryWriteTranslation
{
    public static partial void WriteBinaryHitConeCustom(MutagenWriter writer, IAttackDataGetter item)
    {
        var old = AttackData.Version(writer.MetaData.FormVersion) < AttackData.StrikeAngleVersion;
        writer.Write(old ? item.HitCone / 2 : item.HitCone);
    }

    public static partial void WriteBinaryActionPointsMultCustom(MutagenWriter writer, IAttackDataGetter item)
    {
        var old = AttackData.Version(writer.MetaData.FormVersion) < AttackData.WholeActionPointsVersion;
        writer.Write(old ? item.ActionPointsMult / 2 : item.ActionPointsMult);
    }

    public static partial void WriteBinaryStrikeAngleCustom(MutagenWriter writer, IAttackDataGetter item)
    {
        // Not in the file below form version 0x174
        if (AttackData.Version(writer.MetaData.FormVersion) < AttackData.StrikeAngleVersion) return;
        writer.Write(item.StrikeAngle);
    }
}

partial class AttackDataBinaryOverlay
{
    private int Version => AttackData.Version(_package.FormVersion?.FormVersion);

    public partial float GetHitConeCustom(int location)
    {
        if (_structData.Length < location + 4) return default;
        var value = _structData.Slice(location, 4).Float();
        return Version < AttackData.StrikeAngleVersion ? value * 2 : value;
    }

    public partial float GetActionPointsMultCustom(int location)
    {
        if (_structData.Length < location + 4) return default;
        var value = _structData.Slice(location, 4).Float();
        return Version < AttackData.WholeActionPointsVersion ? value * 2 : value;
    }

    public partial float GetStrikeAngleCustom(int location)
    {
        if (Version < AttackData.StrikeAngleVersion) return AttackData.OldStrikeAngle(Flags, AttackAngle);
        return _structData.Length < location + 4 ? default : _structData.Slice(location, 4).Float();
    }
}
