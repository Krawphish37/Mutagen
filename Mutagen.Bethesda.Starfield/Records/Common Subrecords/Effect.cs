namespace Mutagen.Bethesda.Starfield;

partial class EffectBinaryWriteTranslation
{
    /// <summary>
    /// EFIT always stands behind EFID. An effect that has neither is written with what it has: one with nothing set isn't there
    /// </summary>
    internal static IEffectDataGetter? DataToWrite(IEffectGetter item)
    {
        return item.Data ?? (item.BaseEffect.FormKeyNullable == null ? null : new EffectData());
    }
}
