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
    public static IEnumerable<ATopicReference> Factory(MutagenFrame frame)
    {
        while (frame.TryReadSubrecordHeader(RecordTypes.PDTO, out var _))
        {
            var type = (ATopicReference.TopicType)frame.ReadInt32();
            switch (type)
            {
                case ATopicReference.TopicType.Ref:
                    yield return new TopicReference()
                    {
                        Reference = new FormLink<IDialogTopicGetter>(FormLinkBinaryTranslation.Instance.Parse(frame))
                    };
                    break;
                case ATopicReference.TopicType.Subtype:
                    yield return new TopicReferenceSubtype()
                    {
                        Subtype = new RecordType(frame.ReadInt32())
                    };
                    break;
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