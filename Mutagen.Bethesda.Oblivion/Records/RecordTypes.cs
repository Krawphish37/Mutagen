using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Oblivion.Internals;

// Every subrecord type a reader looks for has to be in this class, as a field or in ReadByHand: a type that isn't is taken
// for one the game's definitions don't know, and lifted out before a record is read (ForeignSubrecords)
public partial class RecordTypes
{
    /// <summary>
    /// EFXX (the OBME plugin's) ends a spell's effects: the FULL after it is not the last effect's. No field reads it, but it
    /// has to stay where it stands (Mage Equipment.esp: 47 spells)
    /// </summary>
    // A field, not a property: a program published trimmed keeps the fields, and only reflection asks for this
    internal static readonly RecordType[] ReadByHand = [new RecordType("EFXX")];
}
