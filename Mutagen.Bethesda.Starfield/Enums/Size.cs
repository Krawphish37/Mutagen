namespace Mutagen.Bethesda.Starfield;

public enum Size
{
    // What the Creation Kit stores when the race override's Size box has no item selected (it saves
    // QComboBox::currentIndex() whether the override is on or not). The game reads the size only when the override's
    // Size bit is set, which no plugin does; the unset value of both programs' constructors is 4 (roundtrip/overnight/uk-o)
    None = -1,
    Small,
    Medium,
    Large,
    ExtraLarge
}