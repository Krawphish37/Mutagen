using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Headers;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Masters;
using Mutagen.Bethesda.Plugins.Records;
using Mutagen.Bethesda.Starfield.Internals;
using Mutagen.Bethesda.Translations.Binary;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

/// <summary>
/// A perk activity (ATAN .. ATAF).<br/>
/// <see cref="IActivityGetter.Configuration"/> (ATAV) is the activity's reflection object as JSON text, kept exactly as
/// stored. Its root "Stream" array holds the FormIDs the object's pointers name, as decimal text: a tracked magic effect,
/// actor value, keyword.<br/>
/// <see cref="IActivityGetter.ConfigurationLinks"/> are those FormIDs as links, in order. They take part in link
/// enumeration and remapping like any other link, and are written back into the text with the writer's master list
/// (an entry that still names the same record keeps its stored digits). When you replace Configuration with a text that
/// holds other FormIDs, the links of the old ones go, and the text is written unchanged; set ConfigurationLinks to the
/// new ones to have them follow the master list again, best after Configuration (see there). To take over another
/// activity, copy the whole object (DeepCopyIn).
/// </summary>
public partial class Activity
{
    private string _configuration = string.Empty;

    /// <summary>
    /// The activity's reflection object as JSON text. Replacing it clears <see cref="ConfigurationLinks"/> when these
    /// were the links of the old text and the new one holds other FormIDs; the same FormIDs keep them, whatever else
    /// has changed. Links that were set for the new text beforehand stay too, unless every one has the ID of the old link
    /// at its place (then only the plugin differs, which the text alone doesn't tell). Setting them after Configuration
    /// always holds.
    /// </summary>
    public string Configuration
    {
        get => _configuration;
        set
        {
            // The old links would be written over the new text's FormIDs
            if (ConfigurationLinks.Count > 0
                && ReflectionMixIn.AreLinksOfOldData(ConfigurationLinks, ActivityMixIn.StoredFormIds(_configuration), ActivityMixIn.StoredFormIds(value)))
            {
                ConfigurationLinks.Clear();
            }
            _configuration = value;
        }
    }
}

public static partial class ActivityMixIn
{
    /// <summary>One entry of the root "Stream" array: where its digits are in the text's UTF-8 bytes, and its value</summary>
    internal readonly record struct StreamEntry(int Start, int Length, uint Raw);

    /// <summary>
    /// The entries of the configuration's root "Stream" array, or none when the text has no such array or isn't JSON,
    /// or when an entry isn't a FormID (then the text is left alone)
    /// </summary>
    internal static IReadOnlyList<StreamEntry> FindStream(string? configuration, out byte[] utf8)
    {
        utf8 = Array.Empty<byte>();
        if (string.IsNullOrEmpty(configuration) || !configuration.Contains("\"Stream\"", StringComparison.Ordinal))
        {
            return Array.Empty<StreamEntry>();
        }
        utf8 = Encoding.UTF8.GetBytes(configuration);
        var ret = new List<StreamEntry>();
        try
        {
            var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var inStream = false;
            while (reader.Read())
            {
                if (!inStream)
                {
                    if (reader.TokenType == JsonTokenType.PropertyName && reader.CurrentDepth == 1 && reader.ValueTextEquals("Stream"))
                    {
                        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) return Array.Empty<StreamEntry>();
                        inStream = true;
                    }
                    continue;
                }
                if (reader.TokenType == JsonTokenType.EndArray && reader.CurrentDepth == 1) return ret;
                switch (reader.TokenType)
                {
                    case JsonTokenType.String
                        when !reader.ValueIsEscaped
                             && uint.TryParse(reader.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var s):
                        ret.Add(new StreamEntry(checked((int)reader.TokenStartIndex + 1), reader.ValueSpan.Length, s));
                        break;
                    case JsonTokenType.Number
                        when uint.TryParse(reader.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var n):
                        ret.Add(new StreamEntry(checked((int)reader.TokenStartIndex), reader.ValueSpan.Length, n));
                        break;
                    default:
                        // Not a FormID: the array isn't what xEdit reads, so no link is made from it
                        return Array.Empty<StreamEntry>();
                }
            }
        }
        catch (JsonException)
        {
        }
        return Array.Empty<StreamEntry>();
    }

    /// <summary>The FormIDs in the text as they are stored, in order</summary>
    internal static uint[] StoredFormIds(string? configuration) =>
        FindStream(configuration, out _).Select(x => x.Raw).ToArray();

    internal static IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> ReadConfigurationLinks(
        string? configuration,
        IReadOnlySeparatedMasterPackage masters)
    {
        var entries = FindStream(configuration, out _);
        if (entries.Count == 0) return Array.Empty<IFormLinkGetter<IStarfieldMajorRecordGetter>>();
        var ret = new IFormLinkGetter<IStarfieldMajorRecordGetter>[entries.Count];
        Span<byte> raw = stackalloc byte[4];
        for (int i = 0; i < ret.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(raw, entries[i].Raw);
            ret[i] = new FormLink<IStarfieldMajorRecordGetter>(FormKeyBinaryTranslation.Instance.Parse(raw, masters));
        }
        return ret;
    }

    /// <summary>
    /// The configuration text to write: each "Stream" entry from its link, with the writer's master list. An entry whose
    /// stored digits still name its link's record keeps them, so an unchanged activity is written as it was read.
    /// </summary>
    internal static string WriteConfiguration(MutagenWriter writer, IActivityGetter item)
    {
        var text = item.Configuration;
        var links = item.ConfigurationLinks;
        if (links.Count == 0) return text;
        var entries = FindStream(text, out var utf8);
        if (entries.Count != links.Count)
        {
            throw new ArgumentException(
                $"Activity configuration holds {entries.Count} Stream FormIDs but ConfigurationLinks has {links.Count}. "
                + "Set ConfigurationLinks to match Configuration, or clear them to write Configuration unchanged.");
        }
        var masters = writer.MetaData.SeparatedMasterPackage!;
        StringBuilder? sb = null;
        var copied = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var link = links[i];
            var entry = entries[i];
            if (FormKey.Factory(masters, new FormID(entry.Raw), reference: true) == link.FormKey) continue;
            uint raw = link.FormKey.IsNull ? 0
                : ReflectionBinaryWriteTranslation.OwnSizeForm(writer, link.FormKey) ?? masters.GetFormID(link.FormKey).Raw;
            sb ??= new StringBuilder(text.Length + 16);
            sb.Append(Encoding.UTF8.GetString(utf8, copied, entry.Start - copied));
            sb.Append(raw.ToString(CultureInfo.InvariantCulture));
            copied = entry.Start + entry.Length;
        }
        if (sb == null) return text;
        sb.Append(Encoding.UTF8.GetString(utf8, copied, utf8.Length - copied));
        return sb.ToString();
    }
}

partial class ActivityBinaryCreateTranslation
{
    public static partial void FillBinaryConfigurationCustom(MutagenFrame frame, IActivity item, PreviousParse lastParsed)
    {
        var subrecord = frame.ReadSubrecord();
        item.Configuration = BinaryStringUtility.ToZString(subrecord.Content, frame.MetaData.Encodings.NonTranslated);
        item.ConfigurationLinks.SetTo(ActivityMixIn.ReadConfigurationLinks(item.Configuration, frame.MetaData.MasterReferences));
    }
}

partial class ActivityBinaryWriteTranslation
{
    public static partial void WriteBinaryConfigurationCustom(MutagenWriter writer, IActivityGetter item)
    {
        StringBinaryTranslation.Instance.Write(
            writer: writer,
            item: ActivityMixIn.WriteConfiguration(writer, item),
            header: RecordTypes.ATAV,
            binaryType: StringBinaryType.Plain);
    }
}

partial class ActivityBinaryOverlay
{
    // Declared by hand, as the property of the class is (generateClassMembers="false" leaves out both)
    partial void ConfigurationCustomParse(OverlayStream stream, int finalPos, int offset);
    public partial string GetConfigurationCustom();
    public string Configuration => GetConfigurationCustom();

    private int? _ConfigurationLocation;
    private IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>>? _configurationLinks;

    partial void ConfigurationCustomParse(OverlayStream stream, int finalPos, int offset)
    {
        _ConfigurationLocation = stream.Position - offset;
    }

    public partial string GetConfigurationCustom() => _ConfigurationLocation.HasValue
        ? BinaryStringUtility.ToZString(
            HeaderTranslation.ExtractSubrecordMemory(_recordData, _ConfigurationLocation.Value, _package.MetaData.Constants),
            encoding: _package.MetaData.Encodings.NonTranslated)
        : string.Empty;

    public IReadOnlyList<IFormLinkGetter<IStarfieldMajorRecordGetter>> ConfigurationLinks =>
        _configurationLinks ??= ActivityMixIn.ReadConfigurationLinks(Configuration, _package.MetaData.MasterReferences);
}
