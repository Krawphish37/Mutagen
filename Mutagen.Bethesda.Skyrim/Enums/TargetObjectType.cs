namespace Mutagen.Bethesda.Skyrim;

// Fallout 4's order, not Fallout 3's (M79). In the packages of the official plugins 10 is on Sit, 11, 18, 19 and 20 on the
// weapon packages (creatures' own on 18, melee practice on 19, archery on 20), 15 on Eat, 22 on UseMagic, 26 on Sleep,
// 27 on Eat and Sit, and 28 on Shout.
public enum TargetObjectType
{
    None = 0,
    Activators = 1,
    Armor = 2,
    Books = 3,
    Containers = 4,
    Doors = 5,
    Ingredients = 6,
    Lights = 7,
    Misc = 8,
    Flora = 9,
    Furniture = 10,
    AnyWeapons = 11,
    Ammo = 12,
    Keys = 13,
    Alchemy = 14,
    Food = 15,
    Clothing = 16,
    AllWearable = 17,
    NoWeapons = 18,
    MeleeWeapons = 19,
    RangedWeapons = 20,
    AnyActorEffects = 21,
    TargetActorEffects = 22,
    TouchActorEffects = 23,
    SelfActorEffects = 24,
    AnyActors = 25,
    BedsFurniture = 26,
    ChairsFurniture = 27,
    Shouts = 28,
}
