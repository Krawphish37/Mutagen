using System.Diagnostics;
using Mutagen.Bethesda.Oblivion.Internals;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Translations.Binary;

namespace Mutagen.Bethesda.Oblivion;

public partial class Spell
{
    public enum SpellType
    {
        Spell = 0,
        Disease = 1,
        Power = 2,
        LesserPower = 3,
        Ability = 4,
        Poison = 5
    }

    public enum SpellLevel
    {
        Novice = 0,
        Apprentice = 1,
        Journeyman = 2,
        Expert = 3,
        Master = 4
    }

    [Flags]
    public enum SpellFlag
    {
        ManualSpellCost = 0x01,
        ImmuneToSilence1 = 0x02,
        PlayerStartSpell = 0x04,
        ImmuneToSilence2 = 0x08,
        AoeIgnoresLos = 0x10,
        ScriptEffectAlwaysApplies = 0x20,
        DisallowAbsorbAndReflect = 0x40,
        TouchSpellExplodesWithoutTarget = 0x80,
    }
    
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    IReadOnlyList<IEffectGetter> IHasEffectsGetter.Effects => Effects;
}

// A spell's name (FULL) can come a second time: OBME spells hold one after the effects' end (EFXX), likely the last
// effect's own name (Mage Equipment.esp, 47 spells). Read into Name, it overwrote the first and was written once. The
// first FULL is the Name; a FULL met once Name is read is kept as unread, in its place, and written back there.
partial class SpellBinaryCreateTranslation
{
    public static partial void FillBinaryNameCustom(MutagenFrame frame, ISpellInternal item, PreviousParse lastParsed)
    {
        if (item.Name != null && MajorRecordUnknownSubrecords.KeepRepeat(item, frame)) return;
        var subrecord = frame.ReadSubrecord();
        item.Name = BinaryStringUtility.ProcessWholeToZString(subrecord.Content, frame.MetaData.Encodings.NonTranslated);
    }
}

partial class SpellBinaryWriteTranslation
{
    public static partial void WriteBinaryNameCustom(MutagenWriter writer, ISpellGetter item)
    {
        StringBinaryTranslation.Instance.WriteNullable(
            writer: writer,
            item: item.Name,
            header: RecordTypes.FULL,
            binaryType: StringBinaryType.NullTerminate);
    }
}

partial class SpellBinaryOverlay
{
    private int? _NameLocation;

    partial void NameCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        if (_NameLocation.HasValue)
        {
            KeepUnknownSubrecord(stream, offset);
            return;
        }
        _NameLocation = stream.Position - offset;
    }

    public partial string? GetNameCustom() => _NameLocation.HasValue
        ? BinaryStringUtility.ProcessWholeToZString(
            HeaderTranslation.ExtractSubrecordMemory(_recordData, _NameLocation.Value, _package.MetaData.Constants),
            encoding: _package.MetaData.Encodings.NonTranslated)
        : null;
}
