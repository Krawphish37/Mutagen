using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class Biome
{
    public enum TypeEnum
    {
        Default,
        Ocean,
        Polar,
        Mountain,
        Swamp,
        Archipelago,
        GasGiant
    }

    // The game's own table of mask names (0x144A57018, indexed by the mask byte in the density-map code): Base, Flow,
    // FlatOuter, FlatInner, Talus, Solid, Path. The noise textures fill the same slots: UX00 (Flow) slot 1, YX00 (Solid) slot 5.
    public enum TerrainMask
    {
        Base,
        Flow,
        FlatOuter,
        FlatInner,
        Talus,
        Solid,
        Path
    }

    /// <summary>From this form version BTPS has its seven items in the object's order; below it the first six are reversed (+9DF850)</summary>
    public const int TerrainSettingsOrderVersion = 458;

    /// <summary>From this form version a BTPS item is 32 bytes; below it 24: four floats and eight bytes the game skips (+9E1CC0)</summary>
    public const int TerrainSettingsItemVersion = 385;

    internal static int Version(ushort? formVersion) => formVersion ?? int.MaxValue;

    internal static int TerrainSettingsItemLength(int formVersion) => formVersion < TerrainSettingsItemVersion ? 24 : 32;

    // The seven items in the order the file has them at a form version
    internal static IBiomeBTPSItemGetter[] TerrainSettingsFileOrder(IBiomeBTPSGetter s, int formVersion) =>
        formVersion < TerrainSettingsOrderVersion
            ? [s.Solid, s.Talus, s.FlatInner, s.FlatOuter, s.Flow, s.Base, s.Path]
            : [s.Base, s.Flow, s.FlatOuter, s.FlatInner, s.Talus, s.Solid, s.Path];

    /// <summary>
    /// Reads BTPS as the game does at a form version. start: the content's position in the file, for the value
    /// position recorder (-1: not recording)
    /// </summary>
    internal static BiomeBTPS ReadTerrainSettings(ReadOnlySpan<byte> content, int formVersion, long start)
    {
        var ret = new BiomeBTPS();
        var order = TerrainSettingsFileOrder(ret, formVersion);
        var names = formVersion < TerrainSettingsOrderVersion
            ? new[] { nameof(ret.Solid), nameof(ret.Talus), nameof(ret.FlatInner), nameof(ret.FlatOuter), nameof(ret.Flow), nameof(ret.Base), nameof(ret.Path) }
            : new[] { nameof(ret.Base), nameof(ret.Flow), nameof(ret.FlatOuter), nameof(ret.FlatInner), nameof(ret.Talus), nameof(ret.Solid), nameof(ret.Path) };
        var length = TerrainSettingsItemLength(formVersion);
        var floats = length == 24 ? 4 : 8;
        for (int i = 0; i < order.Length; i++)
        {
            var item = (BiomeBTPSItem)order[i];
            if (length == 24)
            {
                // What the game's constructor leaves in the values the 24-byte item lacks
                item.NoiseRemapHigh = 1;
                item.AlternateDataContributionMax = 1;
            }
            var at = i * length;
            for (int f = 0; f < floats; f++)
            {
                if (content.Length < at + f * 4 + 4) return ret;
                var value = BinaryPrimitives.ReadSingleLittleEndian(content.Slice(at + f * 4));
                switch (f)
                {
                    case 0: item.NoiseOffsetU = value; break;
                    case 1: item.NoiseOffsetV = value; break;
                    case 2: item.NoiseScaleU = value; break;
                    case 3: item.NoiseScaleV = value; break;
                    case 4: item.NoiseRemapLow = value; break;
                    case 5: item.NoiseRemapHigh = value; break;
                    case 6: item.AlternateDataContributionMin = value; break;
                    default: item.AlternateDataContributionMax = value; break;
                }
                if (start >= 0) ValuePositionRecorder.At($"{names[i]}.{FloatNames[f]}", start + at + f * 4, 4);
            }
        }
        return ret;
    }

    private static readonly string[] FloatNames =
    [
        nameof(BiomeBTPSItem.NoiseOffsetU), nameof(BiomeBTPSItem.NoiseOffsetV), nameof(BiomeBTPSItem.NoiseScaleU),
        nameof(BiomeBTPSItem.NoiseScaleV), nameof(BiomeBTPSItem.NoiseRemapLow), nameof(BiomeBTPSItem.NoiseRemapHigh),
        nameof(BiomeBTPSItem.AlternateDataContributionMin), nameof(BiomeBTPSItem.AlternateDataContributionMax),
    ];
}

partial class BiomeBinaryCreateTranslation
{
    public static partial void FillBinaryTerrainSettingsCustom(MutagenFrame frame, IBiomeInternal item, PreviousParse lastParsed)
    {
        var version = Biome.Version(frame.MetaData.FormVersion);
        if (version >= Biome.TerrainSettingsOrderVersion)
        {
            // The form every file has: the generated reader, from the object's start
            var header = frame.ReadSubrecordHeader(RecordTypes.BTPS);
            item.TerrainSettings = BiomeBTPS.CreateFromBinary(frame.SpawnWithLength(header.ContentLength));
            return;
        }
        var at = ValuePositionRecorder.Here(frame);
        var subrecord = frame.ReadSubrecord();
        item.TerrainSettings = Biome.ReadTerrainSettings(
            subrecord.Content,
            version,
            at >= 0 ? at + subrecord.HeaderLength : -1);
    }
}

partial class BiomeBinaryWriteTranslation
{
    public static partial void WriteBinaryTerrainSettingsCustom(MutagenWriter writer, IBiomeGetter item)
    {
        var version = Biome.Version(writer.MetaData.FormVersion);
        var old = Biome.TerrainSettingsItemLength(version) == 24;
        using (HeaderExport.Subrecord(writer, RecordTypes.BTPS))
        {
            foreach (var entry in Biome.TerrainSettingsFileOrder(item.TerrainSettings, version))
            {
                writer.Write(entry.NoiseOffsetU);
                writer.Write(entry.NoiseOffsetV);
                writer.Write(entry.NoiseScaleU);
                writer.Write(entry.NoiseScaleV);
                if (old)
                {
                    // The eight bytes the game skips
                    writer.WriteZeros(8);
                    continue;
                }
                writer.Write(entry.NoiseRemapLow);
                writer.Write(entry.NoiseRemapHigh);
                writer.Write(entry.AlternateDataContributionMin);
                writer.Write(entry.AlternateDataContributionMax);
            }
        }
    }
}

partial class BiomeBinaryOverlay
{
    private int? _terrainSettingsLocation;

    partial void TerrainSettingsCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _terrainSettingsLocation = stream.Position - offset;
    }

    public partial IBiomeBTPSGetter GetTerrainSettingsCustom()
    {
        if (_terrainSettingsLocation is not { } at) return new BiomeBTPS();
        var content = HeaderTranslation.ExtractSubrecordMemory(_recordData, at, _package.MetaData.Constants);
        var version = Biome.Version(_package.FormVersion?.FormVersion);
        // The current form is the object as defined; an old one is read out, as its items are not where the object has them
        return version >= Biome.TerrainSettingsOrderVersion
            ? BiomeBTPSBinaryOverlay.BiomeBTPSFactory(content, _package)
            : Biome.ReadTerrainSettings(content, version, -1);
    }
}
