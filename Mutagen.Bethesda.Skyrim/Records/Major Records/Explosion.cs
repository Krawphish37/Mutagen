using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Translations.Binary;
using Loqui;
using Loqui.Internal;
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
/// The two older forms of an explosion's DATA in Skyrim.esm, and what of them no field holds.
///
/// Up to form version 28 (6 records: 0002298C, 000247BE, 0004C6CF, 00078C57, 0007EA04, 000877F9; 40 or 44 bytes) DATA
/// is in Fallout 3's order: Force, Damage, Radius, Light, Sound1, Flags, ISRadius, ImpactDataSet, Sound2, then one
/// or two more values. Read in today's order, Force's decimal became Light's link. The links prove the order
/// (000877F9's eighth value is the impact data set 00026113, 0002298C's fifth is the sound 0001C23C). The one or two
/// values at the end have no proven meaning (0, 1 or 2, then 0), so they are kept as read and written back.
///
/// Form version 30 (1 record: 000A036F, 48 bytes) is today's order without VerticalOffsetMult: its eleventh value
/// is 0x141, a flags value and no decimal a person would enter.
///
/// Either form is written back while the record still fits it; otherwise today's 52 bytes.
/// </summary>
internal static class ExplosionStoredData
{
    internal enum Form
    {
        Old,
        NoVerticalOffset,
    }

    /// <param name="State">DATADataTypeState as the read left it; the form is only written while that is unchanged</param>
    internal sealed record Stored(Form Form, byte[] Tail, Explosion.DATADataType State);

    private static readonly ConditionalWeakTable<object, Stored> _stored = new();

    internal static Form? FormOf(ushort formVersion, int length)
    {
        if (formVersion <= 28 && (length == 40 || length == 44)) return Form.Old;
        if (formVersion <= 30 && length == 48) return Form.NoVerticalOffset;
        return null;
    }

    internal static void Note(object record, Stored stored) => _stored.AddOrUpdate(record, stored);

    internal static void Forget(object record) => _stored.Remove(record);

    /// <summary>The length of the DATA the stored form was read from</summary>
    internal static int LengthOf(Stored stored) => stored.Form == Form.Old ? 36 + stored.Tail.Length : 48;

    internal static Stored? Get(IExplosionGetter item)
    {
        if (item is ExplosionBinaryOverlay overlay) return overlay.StoredData;
        return _stored.TryGetValue(item, out var s) ? s : null;
    }

    /// <summary>The stored form, while the record can still be written in it</summary>
    internal static Stored? Fits(IExplosionGetter item, Stored? stored)
    {
        if (stored == null) return null;
        if (item.DATADataTypeState != stored.State) return null;
        // The form goes with the record's form version: a record given another version is read in that version's
        // order, so it is written in it too
        if (FormOf(item.FormVersion, LengthOf(stored)) != stored.Form) return null;
        if (BitConverter.SingleToInt32Bits(item.VerticalOffsetMult) != 0) return null;
        if (stored.Form == Form.Old
            && (!item.PlacedObject.IsNull || !item.SpawnProjectile.IsNull || item.SoundLevel != default(SoundLevel)))
        {
            return null;
        }
        return stored;
    }
}

partial class ExplosionSetterTranslationCommon
{
    // A copy of a record read in an older form keeps that form (and Break0, the state a full read gives it)
    partial void DeepCopyInCustom(IExplosion item, IExplosionGetter rhs, ErrorMaskBuilder? errorMask, TranslationCrystal? copyMask, bool deepCopy)
    {
        // What this object was read as no longer holds once it is copied into
        ExplosionStoredData.Forget(item);
        var stored = ExplosionStoredData.Get(rhs);
        if (stored == null) return;
        if (copyMask != null)
        {
            // A copy of part of the fields does not take the older form along. The state it copied describes that
            // form, not today's: without it, today's whole DATA is written (every value is in a field)
            item.DATADataTypeState = default;
            return;
        }
        if (rhs.DATADataTypeState != stored.State) return;
        item.DATADataTypeState = Explosion.DATADataType.Break0;
        ExplosionStoredData.Note(item, stored with { State = Explosion.DATADataType.Break0 });
    }
}

partial class ExplosionBinaryCreateTranslation
{
    private static float Float(MutagenFrame frame) => FloatBinaryTranslation<MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame);

    private static Explosion.Flag Flags(MutagenFrame frame) => EnumBinaryTranslation<Explosion.Flag, MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame, length: 4);

    public static partial void FillBinaryLightCustom(MutagenFrame frame, IExplosionInternal item)
    {
        var length = checked((int)frame.Remaining);
        // Either older form is read whole here. The frame is then at its end, so the fields after this one read
        // nothing and the generated code marks Break0.
        switch (ExplosionStoredData.FormOf(item.FormVersion, length))
        {
            case ExplosionStoredData.Form.Old:
                item.Force = Float(frame);
                item.Damage = Float(frame);
                item.Radius = Float(frame);
                item.Light.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.Sound1.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.Flags = Flags(frame);
                item.ISRadius = Float(frame);
                item.ImpactDataSet.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.Sound2.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                ExplosionStoredData.Note(item, new(ExplosionStoredData.Form.Old, frame.ReadBytes(length - 36), item.DATADataTypeState | Explosion.DATADataType.Break0));
                return;
            case ExplosionStoredData.Form.NoVerticalOffset:
                item.Light.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.Sound1.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.Sound2.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.ImpactDataSet.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.PlacedObject.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.SpawnProjectile.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
                item.Force = Float(frame);
                item.Damage = Float(frame);
                item.Radius = Float(frame);
                item.ISRadius = Float(frame);
                item.Flags = Flags(frame);
                item.SoundLevel = EnumBinaryTranslation<SoundLevel, MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame, length: 4);
                ExplosionStoredData.Note(item, new(ExplosionStoredData.Form.NoVerticalOffset, [], item.DATADataTypeState | Explosion.DATADataType.Break0));
                return;
        }
        if (frame.Remaining < 4) return;
        item.Light.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
    }

    public static partial void FillBinarySound1Custom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.Sound1.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
    }

    public static partial void FillBinarySound2Custom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.Sound2.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
    }

    public static partial void FillBinaryImpactDataSetCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.ImpactDataSet.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
    }

    public static partial void FillBinaryPlacedObjectCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.PlacedObject.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
    }

    public static partial void FillBinarySpawnProjectileCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.SpawnProjectile.SetTo(FormLinkBinaryTranslation.Instance.Parse(reader: frame));
    }

    public static partial void FillBinaryForceCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.Force = Float(frame);
    }

    public static partial void FillBinaryDamageCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.Damage = Float(frame);
    }

    public static partial void FillBinaryRadiusCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.Radius = Float(frame);
    }

    public static partial void FillBinaryISRadiusCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.ISRadius = Float(frame);
    }

    public static partial void FillBinaryVerticalOffsetMultCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.VerticalOffsetMult = Float(frame);
    }

    public static partial void FillBinaryFlagsCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.Flags = Flags(frame);
    }

    public static partial void FillBinarySoundLevelCustom(MutagenFrame frame, IExplosionInternal item)
    {
        if (frame.Remaining >= 4) item.SoundLevel = EnumBinaryTranslation<SoundLevel, MutagenFrame, MutagenWriter>.Instance.Parse(reader: frame, length: 4);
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

    // Whether the record goes out in the older form it was read in: the first field then writes all of DATA
    private static bool StoredForm(IExplosionGetter item)
        => ExplosionStoredData.Fits(item, ExplosionStoredData.Get(item)) != null;

    public static partial void WriteBinaryLightCustom(MutagenWriter writer, IExplosionGetter item)
    {
        var stored = ExplosionStoredData.Fits(item, ExplosionStoredData.Get(item));
        switch (stored?.Form)
        {
            case ExplosionStoredData.Form.Old:
                Float(writer, item.Force);
                Float(writer, item.Damage);
                Float(writer, item.Radius);
                Link(writer, item.Light);
                Link(writer, item.Sound1);
                Flags(writer, item);
                Float(writer, item.ISRadius);
                Link(writer, item.ImpactDataSet);
                Link(writer, item.Sound2);
                writer.Write(stored.Tail);
                return;
            case ExplosionStoredData.Form.NoVerticalOffset:
                Link(writer, item.Light);
                Link(writer, item.Sound1);
                Link(writer, item.Sound2);
                Link(writer, item.ImpactDataSet);
                Link(writer, item.PlacedObject);
                Link(writer, item.SpawnProjectile);
                Float(writer, item.Force);
                Float(writer, item.Damage);
                Float(writer, item.Radius);
                Float(writer, item.ISRadius);
                Flags(writer, item);
                SoundLevel(writer, item);
                return;
        }
        Link(writer, item.Light);
    }

    public static partial void WriteBinarySound1Custom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Link(writer, item.Sound1);
    }

    public static partial void WriteBinarySound2Custom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Link(writer, item.Sound2);
    }

    public static partial void WriteBinaryImpactDataSetCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Link(writer, item.ImpactDataSet);
    }

    public static partial void WriteBinaryPlacedObjectCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Link(writer, item.PlacedObject);
    }

    public static partial void WriteBinarySpawnProjectileCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Link(writer, item.SpawnProjectile);
    }

    public static partial void WriteBinaryForceCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Float(writer, item.Force);
    }

    public static partial void WriteBinaryDamageCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Float(writer, item.Damage);
    }

    public static partial void WriteBinaryRadiusCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Float(writer, item.Radius);
    }

    public static partial void WriteBinaryISRadiusCustom(MutagenWriter writer, IExplosionGetter item)
    {
        var stored = ExplosionStoredData.Get(item);
        if (ExplosionStoredData.Fits(item, stored) != null) return;
        Float(writer, item.ISRadius);
        // A record read in an older form that no longer fits it goes out in today's form. Its Break0 (set by the
        // read) stops the generated code from writing the three fields after this one, so they are written here.
        if (stored == null || item.DATADataTypeState != stored.State || !stored.State.HasFlag(Explosion.DATADataType.Break0)) return;
        Float(writer, item.VerticalOffsetMult);
        Flags(writer, item);
        SoundLevel(writer, item);
    }

    public static partial void WriteBinaryVerticalOffsetMultCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Float(writer, item.VerticalOffsetMult);
    }

    public static partial void WriteBinaryFlagsCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) Flags(writer, item);
    }

    public static partial void WriteBinarySoundLevelCustom(MutagenWriter writer, IExplosionGetter item)
    {
        if (!StoredForm(item)) SoundLevel(writer, item);
    }
}

partial class ExplosionBinaryOverlay
{
    private bool _storedLooked;
    private ExplosionStoredData.Stored? _storedData;

    // Looked up on first use: DATA's place is only known once the record's subrecords are found
    internal ExplosionStoredData.Stored? StoredData
    {
        get
        {
            if (_storedLooked) return _storedData;
            if (!_DATALocation.HasValue) return null;
            var start = _DATALocation.Value.Min;
            var length = BinaryPrimitives.ReadUInt16LittleEndian(_recordData.Span.Slice(start - 2, 2));
            // The answer is set before the mark that it was looked up: two threads may both work it out, and
            // neither sees the mark without the answer
            ExplosionStoredData.Stored? found = ExplosionStoredData.FormOf(FormVersion, length) switch
            {
                ExplosionStoredData.Form.Old => new(ExplosionStoredData.Form.Old, _recordData.Span.Slice(start + 36, length - 36).ToArray(), DATADataTypeState),
                ExplosionStoredData.Form.NoVerticalOffset => new(ExplosionStoredData.Form.NoVerticalOffset, [], DATADataTypeState),
                _ => null,
            };
            _storedData = found;
            System.Threading.Volatile.Write(ref _storedLooked, true);
            return found;
        }
    }

    // A field's place: its offset in today's form (and the break that says it is absent), in the old form, and in
    // the form without VerticalOffsetMult. -1: that form has no such field.
    private int Place(int current, int old, int noVerticalOffset, Explosion.DATADataType absentWhen = 0)
    {
        if (!_DATALocation.HasValue) return -1;
        int at;
        switch (StoredData?.Form)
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
        var at = Place(0x30, -1, 0x2C, Explosion.DATADataType.Break2);
        return at < 0 ? default : (SoundLevel)BinaryPrimitives.ReadInt32LittleEndian(_recordData.Span.Slice(at, 0x4));
    }
}
