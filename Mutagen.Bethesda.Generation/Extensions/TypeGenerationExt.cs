using Loqui.Generation;
using Mutagen.Bethesda.Generation.Fields;
using Mutagen.Bethesda.Generation.Modules.Plugin;
using Noggog;

namespace Mutagen.Bethesda.Generation;

public static class TypeGenerationExt
{
    public static MutagenFieldData GetFieldData(this TypeGeneration typeGen)
    {
        return typeGen.CustomData.GetOrAdd(Mutagen.Bethesda.Generation.Constants.DataKey, () => new MutagenFieldData(typeGen)) as MutagenFieldData;
    }

    public static string ValueWhenAbsent(this TypeGeneration typeGen)
    {
        if (typeGen.GetFieldData().StartValue is { } startValue) return startValue;
        return typeGen is TypicalTypeGeneration { HasDefault: true, Nullable: false } typical
            ? $"{typeGen.ObjectGen.ObjectName}.{typical.DefaultValueMemberName}"
            : typeGen.GetDefault(getter: true);
    }

    /// <summary>
    /// What an overlay gives for a field of a data subrecord that it doesn't find: where the subrecord is there and ends in
    /// front of the field, the value the game has then
    /// </summary>
    public static string ValueWhenAbsent(this TypeGeneration typeGen, DataType? dataType)
    {
        var cutOff = typeGen.GetFieldData().ValueWhenCutOff;
        if (cutOff == null || dataType == null) return typeGen.ValueWhenAbsent();
        return $"_{dataType.GetFieldData().RecordType}Location.HasValue ? {cutOff} : {typeGen.ValueWhenAbsent()}";
    }

    public static bool NeedsRecordConverter(this TypeGeneration typeGen)
    {
        return typeGen is LoquiType loqui
               && loqui.GetFieldData().HasTrigger;
    }
}