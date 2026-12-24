using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Streams;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Skyrim.Internals;

namespace Mutagen.Bethesda.Skyrim;

public partial class ATopicReference
{
    public enum TopicType
    {
        Ref,
        Subtype
    }
}

partial class ATopicReferenceBinaryCreateTranslation
{
    /// <param name="frame">Frame to read the topics from</param>
    /// <param name="index">The place in its list of the first one read</param>
    public static IEnumerable<ATopicReference> Factory(MutagenFrame frame, int index = 0)
    {
        while (frame.TryReadSubrecordHeader(RecordTypes.PDTO, out var _))
        {
            var at = ValuePositionRecorder.Here(frame);
            if (at >= 0) ValuePositionRecorder.ItemFrom(at, index);
            index++;
            var type = (ATopicReference.TopicType)frame.ReadInt32();
            switch (type)
            {
                case ATopicReference.TopicType.Ref:
                {
                    var reference = new TopicReference()
                    {
                        Reference = new FormLink<IDialogTopicGetter>(FormLinkBinaryTranslation.Instance.Parse(frame))
                    };
                    if (at >= 0)
                    {
                        ValuePositionRecorder.At(nameof(reference.Reference), at + 4, 4);
                        ValuePositionRecorder.End(frame);
                    }
                    yield return reference;
                    break;
                }
                case ATopicReference.TopicType.Subtype:
                {
                    var subtype = new TopicReferenceSubtype()
                    {
                        Subtype = new RecordType(frame.ReadInt32())
                    };
                    if (at >= 0)
                    {
                        ValuePositionRecorder.At(nameof(subtype.Subtype), at + 4, 4);
                        ValuePositionRecorder.End(frame);
                    }
                    yield return subtype;
                    break;
                }
                default:
                    throw new NotImplementedException();
            }
        }
    }
}

partial class ATopicReferenceBinaryWriteTranslation
{
    /// <summary>
    /// The topics at the end of an action (a package's begin, end and change, a patrol point). Fallout 4 reads an action up to its
    /// PDTO and has no other way out, so without a topic it is written with a null link: all 4,583 installed patrol
    /// points have it, and all blocks of the installed packages but those of Say (01CCB6:Skyrim.esm), which have the older TNAM
    /// </summary>
    internal static void WriteAtEnd(MutagenWriter writer, IReadOnlyList<IATopicReferenceGetter> topics)
    {
        Write(writer, topics.Count > 0 ? topics : [new TopicReference()]);
    }

    public static void Write(MutagenWriter writer, IEnumerable<IATopicReferenceGetter> topics)
    {
        foreach (var item in topics)
        {
            using var header = HeaderExport.Subrecord(writer, RecordTypes.PDTO);
            switch (item)
            {
                case ITopicReferenceGetter refGetter:
                    writer.Write((int)ATopicReference.TopicType.Ref);
                    FormLinkBinaryTranslation.Instance.Write(writer, refGetter.Reference);
                    break;
                case ITopicReferenceSubtypeGetter subType:
                    writer.Write((int)ATopicReference.TopicType.Subtype);
                    writer.Write(subType.Subtype.TypeInt);
                    break;
                default:
                    break;
            }
        }
    }
}