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

    internal void EnterFromEverySide()
    {
        this.EntryTypes = EveryEntryType;
        this.Unknown = new byte[] { 0xFF, 0xFF, 0xFF };
    }

    internal static bool HasEveryEntryType(IFurnitureMarkerParametersGetter marker) =>
        marker.EntryTypes == EveryEntryType && !marker.Unknown.Span.ContainsAnyExcept((byte)0xFF);

    /// <summary>One that the flags of a record switch on, before SNAM is read: it holds nothing</summary>
    internal static FurnitureMarkerParameters Blank() => new()
    {
        EntryTypes = default,
        Unknown = new byte[3]
    };
}

partial class FurnitureMarkerParametersBinaryOverlay
{
    public bool Enabled => throw new NotImplementedException();
}