# Equality Checks

!!! bug "Work in Progress"
    Equality functionality exists, but has not been thoroughly tested.  Bugs within may exist.  Please report if you see any.

## Basic Equality
Mutagen generates Equals and Hash functions for all classes based on record content.  Normal C# equality checks can be used:
```cs
bool isEqual = npc1.Equals(npc2);
bool isEqual2 = object.Equals(npc1, npc2);
int hash = npc1.GetHashCode();
```

## Equals Mask
Mutagen generates additional helper classes called Translation Masks.  These can be used to help specify what fields a user wants to check for equality, or hash with.

[:octicons-arrow-right-24: Translation Mask](Translation-Masks.md)

```cs
// Create a mask that will only check EditorID and Name
Npc.TranslationMask mask = new Npc.TranslationMask(defaultOn: false)
{
    EditorID = true,
    Name = true,
};

bool isEqual = npc1.Equals(npc2, mask);
int hash = npc1.GetHashCode(mask);
```

A user can also check equality and get a Mask back as the return value:
```cs
var equalsMask = npc1.GetEqualsMask(npc2);
bool isEditorIdEqual = equalsMask.EditorID;
bool isNameEqual = equalsMask.Name;
bool allFieldsEqual = equalsMask.All(isEqualBool => isEqualBool);
bool anyFieldDiffers = equalsMask.Any(isEqualBool => !isEqualBool);
```

An object that is held as its base class or as an interface is compared by all of its own fields: the level of an Npc (`ANpcLevel`), a condition of a list, two records held as `IMajorRecordGetter`.  The mask is then of the object's own class:
```cs
IMajorRecordGetter record1 = npc1;
IMajorRecordGetter record2 = npc2;
var mask = record1.GetEqualsMask(record2);
if (mask is Npc.Mask<bool> npcMask)
{
    bool isNameEqual = npcMask.Name;
}
```

Two objects of different classes in a field or a list are never equal.  When `GetEqualsMask` is called on such an object itself, the mask can only tell about the fields that it has: a plain `ScriptProperty` against a `ScriptBoolProperty` of the same name (not the other way round), or two classes that have no fields at all (`TerminalMenuItemForceRedraw` and `TerminalMenuItemReturnToDesktop` in Starfield), come out as all equal.  Compare the classes, too, where that can happen:
```cs
IScriptPropertyGetter property1 = ...;
IScriptPropertyGetter property2 = ...;
bool isEqual = property1.Registration.ClassType == property2.Registration.ClassType
    && property1.GetEqualsMask(property2).All(isEqualBool => isEqualBool);
```
