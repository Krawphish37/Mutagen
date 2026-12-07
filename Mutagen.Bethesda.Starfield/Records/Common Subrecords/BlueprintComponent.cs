using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Overlay;
using Mutagen.Bethesda.Plugins.Binary.Translations;

namespace Mutagen.Bethesda.Starfield;

public partial class BlueprintComponentItem
{
    /// <summary>
    /// The size of one BUO4 item at a form version, as the blueprint reader sizes it (+45B9F0)
    /// </summary>
    public static int Length(int formVersion) => formVersion switch
    {
        < 182 => 32,
        < 343 => 36,
        < 380 => 72,
        < 451 => 76,
        < 453 => 160,
        < 469 => 76,
        _ => 36,
    };
}

partial class BlueprintComponentBinaryOverlay
{
    public IReadOnlyList<IBlueprintComponentItemGetter>? Items { get; private set; }

    // The generated list takes one item size; an item's size goes by the record's form version
    partial void ItemsCustomParse(OverlayStream stream, int finalPos, int offset, RecordType type, PreviousParse lastParsed)
    {
        this.Items = BinaryOverlayList.FactoryByStartIndexWithTrigger<IBlueprintComponentItemGetter>(
            stream: stream,
            package: _package,
            finalPos: finalPos,
            itemLength: BlueprintComponentItem.Length(_package.FormVersion?.FormVersion ?? int.MaxValue),
            getter: (s, p) => BlueprintComponentItemBinaryOverlay.BlueprintComponentItemFactory(s, p));
    }
}
