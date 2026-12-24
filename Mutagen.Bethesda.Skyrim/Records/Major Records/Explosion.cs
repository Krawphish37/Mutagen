using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Skyrim;

public partial class Explosion
{
    [Flags]
    public enum Flag
    {
        AlwaysUsesWorldOrientation = 0x002,
        KnockDownAlways = 0x004,
        KnockDownByFormula = 0x008,
        IgnoreLosCheck = 0x010,
        PushExplosionSourceRefOnly = 0x020,
        IgnoreImageSpaceSwap = 0x040,
        Chain = 0x080,
        NoControllerVibration = 0x100,
    }
}

/// <summary>
/// The two older forms of an explosion's DATA in Skyrim.esm.
///
/// Up to form version 28 (6 records: 0002298C, 000247BE, 0004C6CF, 00078C57, 0007EA04, 000877F9; 40 or 44 bytes) DATA
/// is in Fallout 3's order: Force, Damage, Radius, Light, Sound1, Flags, ISRadius, ImpactDataSet, Sound2, SoundLevel.
/// Read in today's order, Force's decimal became Light's link. The links prove the order (000877F9's eighth value is
/// the impact data set 00026113, 0002298C's fifth is the sound 0001C23C), and the sound level is proven by the later
/// records that were made after these: fakeForceBall1024 (00078C57) holds 1, and so do its three copies of the same
/// force and radius (0010FC11, 0002865E and 0002BFA5 of Dragonborn.esm); fakeForceBallTiny (0007EA04) holds 2, as
/// fakeForceBallNudge (000C800D) does. The 44 bytes of form versions 27 and 28 have one value more, 0 in all three
/// records, whose meaning isn't known. What stands behind the sound level is Unknown: that value, or nothing (0 bytes).
///
/// Form version 30 (1 record: 000A036F, 48 bytes) is today's order without VerticalOffsetMult: its eleventh value
/// is 0x141, a flags value and no decimal a person would enter.
///
/// Both are read into the fields, by the full read and the overlay. A record is written in today's form, except one
/// that holds an old form's Unknown (see WritesOldForm), and one of form version 29 or 30, which is written without
/// VerticalOffsetMult while that is 0 (see LeavesOutVerticalOffset).
/// </summary>
internal static class ExplosionStoredData
{
    internal enum Form
    {
        Old,
        NoVerticalOffset,
    }

    /// <summary>
    /// The DATA lengths files hold: 40, 44, 48 (today's form cut at a break, or an older form) and 52. Any other length
    /// is refused by both readers, as official refused it (it read past the end).
    /// </summary>
    internal static void CheckLength(int length)
    {
        if (length is 40 or 44 or 48 or 52) return;
        throw new MalformedDataException($"EXPL DATA of {length} bytes: files hold 40, 44, 48 or 52");
    }

    internal static Form? FormOf(ushort formVersion, int length)
    {
        if (formVersion <= 28 && (length == 40 || length == 44)) return Form.Old;
        if (formVersion <= 30 && length == 48) return Form.NoVerticalOffset;
        return null;
    }

    /// <summary>
    /// Whether DATA is written in the old form: the record holds an old form's Unknown (0 or 4 bytes; null is none), its
    /// form version is 28 or before (where a DATA of 40 or 44 bytes is read as the old form), and none of the fields the
    /// old form has no place for is set (PlacedObject, SpawnProjectile, VerticalOffsetMult). Today's form has no place
    /// for Unknown, so it is written only this way.
    /// </summary>
    internal static bool WritesOldForm(IExplosionGetter item)
    {
        return item.Unknown is { Length: 0 or 4 }
            && item.FormVersion <= 28
            && item.PlacedObject.IsNull
            && item.SpawnProjectile.IsNull
            && BitConverter.SingleToInt32Bits(item.VerticalOffsetMult) == 0;
    }

    /// <summary>
    /// Whether VerticalOffsetMult, Flags and SoundLevel are written right after ISRadius, all three, whatever the
    /// breaks say. A record read in an older form has breaks set from DATA's length (both readers: Break0 to Break2 for
    /// 40 bytes, Break1 and Break2 for 44, Break2 for 48) yet holds values in the fields after them, and a copy keeps
    /// both. A record of form version 30 or before cut at a break would be read back as an older
    /// form, so it is written whole (without VerticalOffsetMult where LeavesOutVerticalOffset says so).
    /// </summary>
    internal static bool WritesTailWithISRadius(IExplosionGetter item)
    {
        if (WritesOldForm(item)) return false;
        var state = item.DATADataTypeState;
        if (state == 0) return false;
        if (item.FormVersion <= 30) return true;
        if (state.HasFlag(Explosion.DATADataType.Break0)
            && BitConverter.SingleToInt32Bits(item.VerticalOffsetMult) != 0)
        {
            return true;
        }
        if ((state.HasFlag(Explosion.DATADataType.Break0) || state.HasFlag(Explosion.DATADataType.Break1))
            && item.Flags != default)
        {
            return true;
        }
        return item.SoundLevel != default;
    }

    /// <summary>
    /// Whether VerticalOffsetMult is left out: form version 29 or 30 has no place for it (000A036F is 48 bytes; all
    /// records from version 31 on are 52), and it is 0. One that is set is written, and both readers take the 52 bytes
    /// in today's order. This goes by the version and the value, not by the breaks: setting SoundLevel clears those.
    /// </summary>
    internal static bool LeavesOutVerticalOffset(IExplosionGetter item)
    {
        return item.FormVersion is 29 or 30
            && BitConverter.SingleToInt32Bits(item.VerticalOffsetMult) == 0;
    }
}

partial class ExplosionBinaryCreateTranslation
{
    // Each value notes its own place for GetValuePositions: the older forms hold it elsewhere than where its step stands
    private static float Float(MutagenFrame frame, string name)
    {
        var at = ValuePositionRecorder.Here(frame);
        var value = FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame);
        ValuePositionRecorder.Value(frame, name, at);
        return value;
    }

    private static FormKey Link(MutagenFrame frame, string name)
    {
        var at = ValuePositionRecorder.Here(frame);
        var value = FormLinkBinaryTranslation.Instance.Parse(reader: frame);
        ValuePositionRecorder.Value(frame, name, at);
        return value;
    }

    private static T EnumOf<T>(MutagenFrame frame, string name)
        where T : struct, Enum
    {
        var at = ValuePositionRecorder.Here(frame);
        var value = EnumBinaryTranslation<T, MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame, length: 4);
        ValuePositionRecorder.Value(frame, name, at);
        return value;
    }

    // An older form is read whole in Light's reader, but its last bytes past 40 are left for the tail fields' readers
    // to step over, so the generated code marks the breaks from DATA's length, as the overlay does (40 bytes: Break0
    // to Break2; 44: Break1 and Break2; 48: Break2). Set by Light's reader, which runs first for every DATA.
    [ThreadStatic] private static int _olderFormLeft;
    // Whether Light's reader took an older form: the readers up to ISRadius then read nothing
    [ThreadStatic] private static bool _olderForm;

    private static bool StepOverOlderForm(MutagenFrame frame, string name)
    {
        if (_olderFormLeft < 4) return false;
        frame.Position += 4;
        _olderFormLeft -= 4;
        // These bytes are another value's, noted where it was read: the step begins anew behind them, with none of its own
        if (ValuePositionRecorder.On)
        {
            ValuePositionRecorder.Drop();
            ValuePositionRecorder.HandRead(frame, name);
        }
        return true;
    }

    public static partial void FillBinaryLightCustom(MutagenFrame frame, IExplosionInternal item)
    {
        var length = checked((int)frame.Remaining);
        _olderFormLeft = 0;
        _olderForm = false;
        ExplosionStoredData.CheckLength(length);
        var start = frame.Position;
        // Either older form is read whole here; the frame is then put back to byte 40 (see _olderFormLeft)
        switch (ExplosionStoredData.FormOf(item.FormVersion, length))
        {
            case ExplosionStoredData.Form.Old:
                item.Force = Float(frame, nameof(item.Force));
                item.Damage = Float(frame, nameof(item.Damage));
                item.Radius = Float(frame, nameof(item.Radius));
                item.Light.SetTo(Link(frame, nameof(item.Light)));
                item.Sound1.SetTo(Link(frame, nameof(item.Sound1)));
                item.Flags = EnumOf<Explosion.Flag>(frame, nameof(item.Flags));
                item.ISRadius = Float(frame, nameof(item.ISRadius));
                item.ImpactDataSet.SetTo(Link(frame, nameof(item.ImpactDataSet)));
                item.Sound2.SetTo(Link(frame, nameof(item.Sound2)));
                item.SoundLevel = EnumOf<SoundLevel>(frame, nameof(item.SoundLevel));
                // The one value more of the 44 bytes, or nothing
                var unknownAt = ValuePositionRecorder.Here(frame);
                item.Unknown = frame.ReadBytes(checked((int)frame.Remaining));
                if (length > 40) ValuePositionRecorder.Value(frame, nameof(item.Unknown), unknownAt);
                LeaveTail(frame, start, length);
                return;
            case ExplosionStoredData.Form.NoVerticalOffset:
                item.Light.SetTo(Link(frame, nameof(item.Light)));
                item.Sound1.SetTo(Link(frame, nameof(item.Sound1)));
                item.Sound2.SetTo(Link(frame, nameof(item.Sound2)));
                item.ImpactDataSet.SetTo(Link(frame, nameof(item.ImpactDataSet)));
                item.PlacedObject.SetTo(Link(frame, nameof(item.PlacedObject)));
                item.SpawnProjectile.SetTo(Link(frame, nameof(item.SpawnProjectile)));
                item.Force = Float(frame, nameof(item.Force));
                item.Damage = Float(frame, nameof(item.Damage));
                item.Radius = Float(frame, nameof(item.Radius));
                item.ISRadius = Float(frame, nameof(item.ISRadius));
                item.Flags = EnumOf<Explosion.Flag>(frame, nameof(item.Flags));
                item.SoundLevel = EnumOf<SoundLevel>(frame, nameof(item.SoundLevel));
                LeaveTail(frame, start, length);
                return;
        }
        if (frame.Remaining < 4) return;
        item.Light.SetTo(Link(frame, nameof(item.Light)));
    }

    private static void LeaveTail(MutagenFrame frame, long start, int length)
    {
        _olderForm = true;
        _olderFormLeft = length - 40;
        frame.Position = start + 40;
    }

    public static partial void FillBinarySound1Custom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.Sound1.SetTo(Link(frame, nameof(item.Sound1)));
    }

    public static partial void FillBinarySound2Custom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.Sound2.SetTo(Link(frame, nameof(item.Sound2)));
    }

    public static partial void FillBinaryImpactDataSetCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.ImpactDataSet.SetTo(Link(frame, nameof(item.ImpactDataSet)));
    }

    public static partial void FillBinaryPlacedObjectCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.PlacedObject.SetTo(Link(frame, nameof(item.PlacedObject)));
    }

    public static partial void FillBinarySpawnProjectileCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.SpawnProjectile.SetTo(Link(frame, nameof(item.SpawnProjectile)));
    }

    public static partial void FillBinaryForceCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.Force = Float(frame, nameof(item.Force));
    }

    public static partial void FillBinaryDamageCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.Damage = Float(frame, nameof(item.Damage));
    }

    public static partial void FillBinaryRadiusCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.Radius = Float(frame, nameof(item.Radius));
    }

    public static partial void FillBinaryISRadiusCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (_olderForm) return;
        if (frame.Remaining >= 4) item.ISRadius = Float(frame, nameof(item.ISRadius));
    }

    public static partial void FillBinaryVerticalOffsetMultCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (StepOverOlderForm(frame, nameof(item.VerticalOffsetMult))) return;
        if (frame.Remaining >= 4) item.VerticalOffsetMult = Float(frame, nameof(item.VerticalOffsetMult));
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (StepOverOlderForm(frame, nameof(item.Flags))) return;
        if (frame.Remaining >= 4) item.Flags = EnumOf<Explosion.Flag>(frame, nameof(item.Flags));
    }

    public static partial void FillBinarySoundLevelCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (StepOverOlderForm(frame, nameof(item.SoundLevel))) return;
        if (frame.Remaining >= 4) item.SoundLevel = EnumOf<SoundLevel>(frame, nameof(item.SoundLevel));
    }
}

partial class ExplosionBinaryWriteTranslation
{
    private static void Float(MutagenWriter writer, float value) => FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Write(writer: writer, item: value);

    private static void Link<T>(MutagenWriter writer, IFormLinkGetter<T> link)
        where T : class, IMajorRecordGetter
        => FormLinkBinaryTranslation.Instance.Write(writer: writer, item: link);

    private static void Flags(MutagenWriter writer, IExplosionGetter item)
        => EnumBinaryTranslation<Explosion.Flag, MutagenFrame, MutagenWriter>.Instance.Write(writer, item.Flags, length: 4);

    private static void SoundLevel(MutagenWriter writer, IExplosionGetter item)
        => EnumBinaryTranslation<SoundLevel, MutagenFrame, MutagenWriter>.Instance.Write(writer, item.SoundLevel, length: 4);

    public static partial void WriteBinaryLightCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!ExplosionStoredData.WritesOldForm(item))
        {
            Link(writer, item.Light);
            return;
        }
        // The whole old form here; the writers of the fields after Light write nothing
        Float(writer, item.Force);
        Float(writer, item.Damage);
        Float(writer, item.Radius);
        Link(writer, item.Light);
        Link(writer, item.Sound1);
        Flags(writer, item);
        Float(writer, item.ISRadius);
        Link(writer, item.ImpactDataSet);
        Link(writer, item.Sound2);
        SoundLevel(writer, item);
        writer.Write(item.Unknown!.Value.Span);
    }

    public static partial void WriteBinarySound1Custom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Link(writer, item.Sound1);
    }

    public static partial void WriteBinarySound2Custom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Link(writer, item.Sound2);
    }

    public static partial void WriteBinaryImpactDataSetCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Link(writer, item.ImpactDataSet);
    }

    public static partial void WriteBinaryPlacedObjectCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Link(writer, item.PlacedObject);
    }

    public static partial void WriteBinarySpawnProjectileCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Link(writer, item.SpawnProjectile);
    }

    public static partial void WriteBinaryForceCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Float(writer, item.Force);
    }

    public static partial void WriteBinaryDamageCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Float(writer, item.Damage);
    }

    public static partial void WriteBinaryRadiusCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Float(writer, item.Radius);
    }

    public static partial void WriteBinaryISRadiusCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item)) return;
        Float(writer, item.ISRadius);
        // A record read in an older form (see ExplosionStoredData) holds values after its break, which stops the
        // generated code from writing them: all three are written here, in today's form, and the three writers
        // below write nothing
        if (!ExplosionStoredData.WritesTailWithISRadius(item)) return;
        if (!ExplosionStoredData.LeavesOutVerticalOffset(item)) Float(writer, item.VerticalOffsetMult);
        Flags(writer, item);
        SoundLevel(writer, item);
    }

    public static partial void WriteBinaryVerticalOffsetMultCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item) || ExplosionStoredData.WritesTailWithISRadius(item)) return;
        if (ExplosionStoredData.LeavesOutVerticalOffset(item)) return;
        Float(writer, item.VerticalOffsetMult);
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item) || ExplosionStoredData.WritesTailWithISRadius(item)) return;
        Flags(writer, item);
    }

    public static partial void WriteBinarySoundLevelCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (ExplosionStoredData.WritesOldForm(item) || ExplosionStoredData.WritesTailWithISRadius(item)) return;
        SoundLevel(writer, item);
    }
}

partial class ExplosionBinaryOverlay
{
    private bool _formLooked;
    private ExplosionStoredData.Form? _form;

    // The older form DATA is stored in, if any: looked up on first use, as DATA's place is only known once the
    // record's subrecords are found
    private ExplosionStoredData.Form? DataForm
    {
        get
        {
            if (_formLooked) return _form;
            if (!_DATALocation.HasValue) return null;
            var start = _DATALocation.Value.Min;
            var length = BinaryPrimitives.ReadUInt16LittleEndian(_recordData.Span.Slice(start - 2, 2));
            // The answer is set before the mark that it was looked up: two threads may both work it out, and
            // neither sees the mark without the answer
            ExplosionStoredData.CheckLength(length);
            var found = ExplosionStoredData.FormOf(FormVersion, length);
            _form = found;
            System.Threading.Volatile.Write(ref _formLooked, true);
            return found;
        }
    }

    // A field's place: its offset in today's form (and the break that says it is absent), in the old form, and in
    // the form without VerticalOffsetMult. -1: that form has no such field.
    private int Place(int current, int old, int noVerticalOffset, Explosion.DATADataType absentWhen = 0)
    {
        if (!_DATALocation.HasValue) return -1;
        int at;
        switch (DataForm)
        {
            case ExplosionStoredData.Form.Old:
                at = old;
                break;
            case ExplosionStoredData.Form.NoVerticalOffset:
                at = noVerticalOffset;
                break;
            default:
                if (absentWhen != 0 && DATADataTypeState.HasFlag(absentWhen)) return -1;
                at = current;
                break;
        }
        if (at < 0) return -1;
        at += _DATALocation.Value.Min;
        return _DATALocation.Value.Max - at + 1 >= 4 ? at : -1;
    }

    private IFormLinkGetter<T> LinkAt<T>(int current, int old)
        where T : class, IMajorRecordGetter
    {
        var at = Place(current, old, current);
        return at < 0 ? FormLink<T>.Null : FormLinkBinaryTranslation.Instance.OverlayFactory<T>(_package, _recordData.Span.Slice(at, 0x4), isSet: true);
    }

    private float FloatAt(int current, int old)
    {
        var at = Place(current, old, current);
        return at < 0 ? default : _recordData.Slice(at, 4).Float();
    }

    public partial IFormLinkGetter<ILightGetter> GetLightCustom() => LinkAt<ILightGetter>(0x0, 0xC);
    public partial IFormLinkGetter<ISoundDescriptorGetter> GetSound1Custom() => LinkAt<ISoundDescriptorGetter>(0x4, 0x10);
    public partial IFormLinkGetter<ISoundDescriptorGetter> GetSound2Custom() => LinkAt<ISoundDescriptorGetter>(0x8, 0x20);
    public partial IFormLinkGetter<IImpactDataSetGetter> GetImpactDataSetCustom() => LinkAt<IImpactDataSetGetter>(0xC, 0x1C);
    public partial IFormLinkGetter<IExplodeSpawnGetter> GetPlacedObjectCustom() => LinkAt<IExplodeSpawnGetter>(0x10, -1);
    public partial IFormLinkGetter<IProjectileGetter> GetSpawnProjectileCustom() => LinkAt<IProjectileGetter>(0x14, -1);
    public partial Single GetForceCustom() => FloatAt(0x18, 0x0);
    public partial Single GetDamageCustom() => FloatAt(0x1C, 0x4);
    public partial Single GetRadiusCustom() => FloatAt(0x20, 0x8);
    public partial Single GetISRadiusCustom() => FloatAt(0x24, 0x18);

    // What the old form has behind SoundLevel: one value (44 bytes) or nothing (40)
    public ReadOnlyMemorySlice<byte>? Unknown
    {
        get
        {
            if (DataForm != ExplosionStoredData.Form.Old || !_DATALocation.HasValue) return null;
            var start = _DATALocation.Value.Min + 40;
            var length = _DATALocation.Value.Max - start + 1;
            return _recordData.Slice(start, length);
        }
    }

    public partial Single GetVerticalOffsetMultCustom()
    {
        var at = Place(0x28, -1, -1, Explosion.DATADataType.Break0);
        return at < 0 ? default : _recordData.Slice(at, 4).Float();
    }

    public partial Explosion.Flag GetFlagsCustom()
    {
        var at = Place(0x2C, 0x14, 0x28, Explosion.DATADataType.Break1);
        return at < 0 ? default : (Explosion.Flag)BinaryPrimitives.ReadInt32LittleEndian(_recordData.Span.Slice(at, 0x4));
    }

    public partial SoundLevel GetSoundLevelCustom()
    {
        var at = Place(0x30, 0x24, 0x2C, Explosion.DATADataType.Break2);
        return at < 0 ? default : (SoundLevel)BinaryPrimitives.ReadInt32LittleEndian(_recordData.Span.Slice(at, 0x4));
    }
}
