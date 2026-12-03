namespace Mutagen.Bethesda.Starfield;

public partial class ScriptProperty
{
    public enum Flag
    {
        Edited = 0x01,
        Removed = 0x03
    }

    public enum Type
    {
        None = 0,
        Object = 1,
        String = 2,
        Int = 3,
        Float = 4,
        Bool = 5,
        Variable = 6,
        Struct = 7,
        ArrayOfObject = 11,
        ArrayOfString = 12,
        ArrayOfInt = 13,
        ArrayOfFloat = 14,
        ArrayOfBool = 15,
        ArrayOfVariable = 16,
        ArrayOfStruct = 17
    }
}

public partial class ScriptObjectProperty
{
    /// <summary>
    /// What an object handle points at. The names describe what the game's code handles: it has no label for the kinds.
    /// </summary>
    public enum HandleKindEnum
    {
        /// <summary>
        /// A form, or one of a quest's aliases when Alias is not -1
        /// </summary>
        FormOrAlias = 0,
        /// <summary>
        /// An item in a form's inventory
        /// </summary>
        InventoryItem = 1,
        /// <summary>
        /// A magic effect running on an actor
        /// </summary>
        ActiveMagicEffect = 2,
        /// <summary>
        /// An input layer; Object's four bytes are then a plain number
        /// </summary>
        InputLayer = 3,
    }
}

internal partial class ScriptPropertyBinaryOverlay
{
    public string Name => throw new NotImplementedException();

    public ScriptProperty.Flag Flags => throw new NotImplementedException();
}