using System.Buffers.Binary;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Exceptions;
using Mutagen.Bethesda.Starfield.Internals;
using Noggog;

namespace Mutagen.Bethesda.Starfield;

public partial class TraversalReference
{
    /// <summary>
    /// Jump is implicit depending on whether Traversal is null,
    /// and is not kept on the Flags property
    /// </summary>
    [Flags]
    public enum Flag
    {
        ActivatorMustBeOpened = 0x1,
        ActivatorMustBeClosed = 0x2,
        /// <summary>
        /// A jump carries its parameters in the entry (JumpVector) and has no traversal form
        /// </summary>
        Jump = 0x4
    }
}

partial class TraversalReferenceBinaryCreateTranslation
{
    public const int HasNoTraversal = 0x4;

    public static readonly ITraversalReferenceGetter Zeroed = new TraversalReference()
    {
        // ToDo
        // Dont require Starfield modkey
        Traversal = FormKey.Factory("000000:Starfield.esm").ToNullableLink<ITraversalGetter>()
    };

    public static readonly TraversalReference.TranslationMask _equalsMask = new(false)
    {
        From = true,
        Index = true
    };
    
    // An entry is 0x34 bytes, or 0x38 with a traversal FormID (flag 4 clear). What is left of XTV2 when it can't hold
    // a whole entry is fluff: read as an entry, it ran past XTV2's end into the next subrecord (C191).
    public static bool HoldsEntry(ReadOnlySpan<byte> rest)
    {
        if (rest.Length < 0x34) return false;
        var flags = BinaryPrimitives.ReadInt32LittleEndian(rest.Slice(0x28));
        return Enums.HasFlag(flags, HasNoTraversal) || rest.Length >= 0x38;
    }

    /// <summary>
    /// C83: a traversal list's NumTraversalFluffBytes, read just before (the list's subrecord ends here). It counts the
    /// bytes after the last traversal, so its position is those bytes, converted (their count is the value, not their
    /// content). With no such bytes there is nothing to point at: the field is noted as filled, with no position (C75).
    /// </summary>
    public static void NoteFluffBytes(MutagenFrame frame, string name, uint fluffBytes)
    {
        if (fluffBytes == 0)
        {
            ValuePositionRecorder.Filled(name);
            return;
        }
        var end = ValuePositionRecorder.Pos(frame);
        ValuePositionRecorder.At(name, end - fluffBytes, checked((int)fluffBytes), converted: true);
    }

    public static TraversalReference.Flag GetFlags(int flags) =>
        ((TraversalReference.Flag)flags).SetFlag(TraversalReference.Flag.Jump, false);

    public static partial void FillBinaryTraversalCustom(
        MutagenFrame frame,
        ITraversalReference item)
    {
        var flagsAt = ValuePositionRecorder.Here(frame);
        var flags = frame.ReadInt32();
        var at = ValuePositionRecorder.Here(frame);
        if (!Enums.HasFlag(flags, HasNoTraversal))
        {
            item.Traversal.SetTo(FormKeyBinaryTranslation.Instance.Parse(frame));
            ValuePositionRecorder.Value(frame, nameof(item.Traversal), at);
        }
        else
        {
            item.Traversal.SetToNull();
        }

        item.Flags = GetFlags(flags);
        // The no-traversal bit says whether the traversal follows; it isn't kept in Flags
        if (flagsAt >= 0) ValuePositionRecorder.At(nameof(item.Flags), flagsAt, 4, ~(ulong)HasNoTraversal & 0xFFFF_FFFF);
        // C221: four half-precision floats
        at = ValuePositionRecorder.Here(frame);
        item.StartHeading = HalfBinaryTranslation.Instance.Parse(frame);
        ValuePositionRecorder.Value(frame, nameof(item.StartHeading), at);
        at = ValuePositionRecorder.Here(frame);
        item.EndHeading = HalfBinaryTranslation.Instance.Parse(frame);
        ValuePositionRecorder.Value(frame, nameof(item.EndHeading), at);
        at = ValuePositionRecorder.Here(frame);
        item.StartSpaceRadius = HalfBinaryTranslation.Instance.Parse(frame);
        ValuePositionRecorder.Value(frame, nameof(item.StartSpaceRadius), at);
        at = ValuePositionRecorder.Here(frame);
        item.EndSpaceRadius = HalfBinaryTranslation.Instance.Parse(frame);
        ValuePositionRecorder.Value(frame, nameof(item.EndSpaceRadius), at);
    }
 
    public static ExtendedList<TraversalReference> Parse( 
        MutagenFrame reader,
        out uint fluffBytes)
    {
        fluffBytes = 0;
        var ret = new ExtendedList<TraversalReference>(); 
        while (!reader.Complete) 
        {
            var remaining = checked((uint)reader.Remaining);
            try
            {
                if (ValuePositionRecorder.On) ValuePositionRecorder.Item(reader, ret.Count);
                if (!HoldsEntry(reader.GetSpan(checked((int)Math.Min(remaining, 0x38))))
                    || !TraversalReference.TryCreateFromBinary(reader, out var subItem)
                    || Zeroed.Equals(subItem, _equalsMask))
                {
                    if (ValuePositionRecorder.On) ValuePositionRecorder.Drop();
                    fluffBytes = remaining;
                    reader.SkipRemainingBytes();
                    break;
                }
                if (ValuePositionRecorder.On) ValuePositionRecorder.End(reader);
            
                ret.Add(subItem); 
            }
            catch (ArgumentOutOfRangeException)
            {
                if (ValuePositionRecorder.On) ValuePositionRecorder.Drop();
                // Expected to occur within Starfield.esm, due to fluff bytes of unknown length
                fluffBytes = remaining;
                reader.SkipRemainingBytes();
                break;
            }
        } 
        return ret; 
    } 
}

partial class TraversalReferenceBinaryWriteTranslation
{
    public static partial void WriteBinaryTraversalCustom(
        MutagenWriter writer,
        ITraversalReferenceGetter item)
    {
        var trav = item.Traversal;
        var flags = item.Flags.SetFlag(TraversalReference.Flag.Jump, trav.IsNull);
        writer.Write((int)flags);
        if (!trav.IsNull)
        {
            FormKeyBinaryTranslation.Instance.Write(writer, trav);
        }
        HalfBinaryTranslation.Instance.Write(writer, item.StartHeading);
        HalfBinaryTranslation.Instance.Write(writer, item.EndHeading);
        HalfBinaryTranslation.Instance.Write(writer, item.StartSpaceRadius);
        HalfBinaryTranslation.Instance.Write(writer, item.EndSpaceRadius);
    }

    public static void TraversalsListWriterHelper(
        MutagenWriter writer,
        IReadOnlyList<ITraversalReferenceGetter>? items,
        uint numTraversalFluffBytes)
    {
        if (items == null) return; 
        try 
        { 
            try 
            { 
                using (HeaderExport.Subrecord( 
                           writer, 
                           RecordTypes.XTV2,  
                           overflowRecord: RecordTypes.XXXX, 
                           out var writerToUse)) 
                { 
                    foreach (var item in items) 
                    { 
                        ((TraversalReferenceBinaryWriteTranslation)((IBinaryItem)item).BinaryWriteTranslator).Write(
                            item: item,
                            writer: writerToUse);
                    } 
                    writerToUse.WriteZeros(numTraversalFluffBytes);
                } 
            } 
            catch (OverflowException overflow) 
            { 
                throw new OverflowException( 
                    $"Cell traversals had an overflow with {items?.Count} items.", 
                    overflow); 
            } 
        } 
        catch (Exception ex) 
        { 
            SubrecordException.EnrichAndThrow(ex, RecordTypes.XTV2);
            throw;
        }
    }
}

partial class TraversalReferenceBinaryOverlay
{
    private int RawFlags => BinaryPrimitives.ReadInt32LittleEndian(_structData.Slice(0x28));

    private bool HasFormKey => !Enums.HasFlag(RawFlags, TraversalReferenceBinaryCreateTranslation.HasNoTraversal);

    public TraversalReference.Flag Flags => TraversalReferenceBinaryCreateTranslation.GetFlags(RawFlags);

    public partial IFormLinkNullableGetter<ITraversalGetter> GetTraversalCustom(int location)
    {
        if (HasFormKey)
        {
            return FormLinkBinaryTranslation.Instance.NullableOverlayFactory<ITraversalGetter>(_package, _structData.Slice(0x2C));
        }
        else
        {
            return FormLinkNullable<ITraversalGetter>.Null;
        }
    }

    // C221: the four halves after the traversal FormID (or after the flags when there is none)
    private int HalvesOffset => HasFormKey ? 0x30 : 0x2C;
    public Half StartHeading => HalfBinaryTranslation.Read(_structData.Slice(HalvesOffset));
    public Half EndHeading => HalfBinaryTranslation.Read(_structData.Slice(HalvesOffset + 2));
    public Half StartSpaceRadius => HalfBinaryTranslation.Read(_structData.Slice(HalvesOffset + 4));
    public Half EndSpaceRadius => HalfBinaryTranslation.Read(_structData.Slice(HalvesOffset + 6));

    public static IReadOnlyList<ITraversalReferenceGetter> Factory(
        OverlayStream stream, BinaryOverlayFactoryPackage package,
        long finalPos, int offset, PreviousParse lastParsed,
        out uint fluffBytes)
    {
        stream.ReadSubrecordHeader(RecordTypes.XTV2);
        return BinaryOverlayList.FactoryByArray(
            mem: stream.RemainingMemory,
            package: package,
            getter: (s, p) =>
            {
                return TraversalReferenceFactory(s, p);
            },
            locs: GetLocs(stream, package, finalPos, offset, lastParsed, out fluffBytes));
    }

    public static IReadOnlyList<int> GetLocs(
        OverlayStream stream, BinaryOverlayFactoryPackage package,
        long finalPos, int offset, PreviousParse lastParsed,
        out uint fluffBytes)
    {
        // Entries are at least 0x34 bytes, so this is an upper bound on the count
        List<int> locs = new(capacity: checked((int)Math.Max(0, (finalPos - stream.Position) / 0x34)));
        var startingPos = stream.Position;
        fluffBytes = 0;
        while (stream.Position < finalPos)
        {
            var remaining = checked((uint)(finalPos - stream.Position));
            if (!TraversalReferenceBinaryCreateTranslation.HoldsEntry(stream.GetSpan(checked((int)Math.Min(remaining, 0x38)))))
            {
                fluffBytes = remaining;
                break;
            }
            try
            {
                var itemPos = stream.Position;
                var bytes = stream.ReadMemory(0x10);
                if (!bytes.Span.ContainsAnyExcept((byte)0))
                {
                    fluffBytes = remaining;
                    break;
                }
                locs.Add(itemPos - startingPos);
                stream.Position += 0x18;
                var flags = stream.ReadInt32();
                if (Enums.HasFlag(flags, 4))
                {
                    stream.Position += 8;
                }
                else
                {
                    stream.Position += 12;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                // Expected to occur within Starfield.esm, due to fluff bytes of unknown length
                fluffBytes = remaining;
                stream.Position += checked((int)remaining);
                break;
            }
        }

        stream.Position = checked((int)finalPos);

        return locs;
    }

    partial void CustomFactoryEnd(OverlayStream stream, int finalPos, int offset)
    {
        stream.Position += 0x30 + (HasFormKey ? 8 : 4);
    }
}