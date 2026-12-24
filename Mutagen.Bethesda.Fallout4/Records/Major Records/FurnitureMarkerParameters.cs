namespace Mutagen.Bethesda.Fallout4;

public partial class FurnitureMarkerParameters
{
    /// <summary>
    /// Every bit: the marker can be entered from every side. A new one starts so. Of the 5,983 markers of furniture and 5,057 of
    /// terminals in the plugins at hand none holds 0, and one below form version 125, which has no place for it, gets every
    /// bit from the game (Fallout4.esm, 01968A)
    /// </summary>
    internal const Furniture.EntryParameterType EveryEntryType = (Furniture.EntryParameterType)0xFF;

    partial void CustomCtor() => EnterFromEverySide();

    internal static byte[] EveryUnknown => [0xFF, 0xFF, 0xFF];

    internal void EnterFromEverySide()
    {
        this.EntryTypes = EveryEntryType;
        this.Unknown = EveryUnknown;
    }

    /// <summary>One that the flags of a record switch on, before SNAM is read: it holds nothing</summary>
    internal static FurnitureMarkerParameters Blank() => new()
    {
        EntryTypes = default,
        Unknown = new byte[3]
    };
}

partial class FurnitureMarkerParametersSetterCommon
{
    private static void EntryTypesCustomClear(IFurnitureMarkerParameters item) => item.EntryTypes = FurnitureMarkerParameters.EveryEntryType;

    private static void UnknownCustomClear(IFurnitureMarkerParameters item) => item.Unknown = FurnitureMarkerParameters.EveryUnknown;
}

partial class FurnitureMarkerParametersBinaryOverlay
{
    public bool Enabled => throw new NotImplementedException();
}