using Loqui.Generation;
using Noggog.StructuredStrings;

namespace Mutagen.Bethesda.Generation.Fields;

public class BreakType : TypeGeneration
{
    public override bool IsEnumerable => throw new NotImplementedException();

    public override bool IsClass => throw new NotImplementedException();

    public override bool HasDefault => throw new NotImplementedException();

    public override bool CopyNeedsTryCatch => throw new NotImplementedException();

    public override CopyLevel CopyLevel => CopyLevel.All;

    public int Index;

    /// <summary>
    /// An object made in code ends here (xml newEndsHere="true"), because the records of the game do: what stands behind
    /// the break is written once something is set there
    /// </summary>
    public bool NewEndsHere;

    public BreakType()
    {
        IntegrateField = false;
    }

    public override string GenerateACopy(string rhsAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateClear(StructuredStringBuilder sb, Accessor accessorPrefix)
    {
        throw new NotImplementedException();
    }

    public override async Task GenerateForClass(StructuredStringBuilder sb)
    {
        throw new NotImplementedException();
    }

    public override void GenerateForCopy(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, Accessor copyMaskAccessor, bool protectedMembers, bool deepCopy)
    {
        // A copy goes on past a break: what stands behind it is blank and has to be so in the copy too, which may have
        // held something there (the mark itself is copied as a field)
    }

    public override void GenerateForEquals(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, Accessor maskAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateForEqualsMask(StructuredStringBuilder sb, Accessor accessor, Accessor rhsAccessor, string retAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateForNullableCheck(StructuredStringBuilder sb, Accessor accessor, string checkMaskAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateForHash(StructuredStringBuilder sb, Accessor accessor, string hashResultAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateForInterface(StructuredStringBuilder sb, bool getter, bool internalInterface)
    {
        throw new NotImplementedException();
    }

    public override void GenerateGetNth(StructuredStringBuilder sb, Accessor identifier)
    {
        throw new NotImplementedException();
    }

    public override void GenerateSetNth(StructuredStringBuilder sb, Accessor accessor, Accessor rhs, bool internalUse)
    {
        throw new NotImplementedException();
    }

    public override void GenerateToString(StructuredStringBuilder sb, string name, Accessor accessor, string sbAccessor)
    {
        throw new NotImplementedException();
    }

    public override void GenerateUnsetNth(StructuredStringBuilder sb, Accessor identifier)
    {
        throw new NotImplementedException();
    }

    public override string GetDuplicate(Accessor accessor)
    {
        throw new NotImplementedException();
    }

    public override string SkipCheck(Accessor copyMaskAccessor, bool deepCopy)
    {
        throw new NotImplementedException();
    }

    public override string TypeName(bool getter, bool needsCovariance = false)
    {
        throw new NotImplementedException();
    }
}