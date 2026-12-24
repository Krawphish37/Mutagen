using Loqui;
using Loqui.Generation;
using Mutagen.Bethesda.Generation;
using Mutagen.Bethesda.Generation.Fields;
using Mutagen.Bethesda.Generation.Generator;

namespace Mutagen.Bethesda.Pex.Generator;

public class PexGenerationConstructor : IGenerationConstructor
{
    public LoquiGenerator Construct()
    {
        LoquiGenerator gen = new LoquiGenerator(typical: false)
        {
            NullableDefault = false,
            ToStringDefault = false,
            MaskModule = new MutagenMaskModule(),
        };
        gen.AddTypicalTypeAssociations();
        gen.Add(gen.MaskModule);
        gen.MaskModule.AddTypeAssociation<Loqui.Generation.ListType>(new ListMaskGeneration());
        gen.ReplaceTypeAssociation<Loqui.Generation.ListType, MutagenListType>();
        gen.ReplaceTypeAssociation<Loqui.Generation.ArrayType, MutagenArrayType>();
        gen.ReplaceTypeAssociation<Loqui.Generation.LoquiType, MutagenLoquiType>();

        var dir = new DirectoryInfo("../../../../Mutagen.Bethesda.Core/Pex/DataTypes");
        var pexProto = gen.AddProtocol(
            new ProtocolGeneration(
                gen,
                new ProtocolKey("Pex"),
                dir)
            {
                DefaultNamespace = "Mutagen.Bethesda.Pex"
            });
        var projFile = new FileInfo(Path.Combine(pexProto.GenerationFolder.FullName, "../../Mutagen.Bethesda.Core.csproj"));
        pexProto.AddProjectToModify(projFile);
        return gen;
    }
}
