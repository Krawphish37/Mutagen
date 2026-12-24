using Mutagen.Bethesda.Plugins;
using Noggog;

namespace Mutagen.Bethesda.Fallout3;

public partial class EnableParent
{
    [Flags]
    public enum Flag
    {
        SetEnableStateToOppositeOfParent = 0x01,
        PopIn = 0x02,
    }

    /// <summary>
    /// Off for as long as the player is on, which is always. False when the game, and with it the player's FormKey, can't be told
    /// </summary>
    internal bool TrySetToOppositeOfPlayer(IFallout3MajorRecordGetter placed)
    {
        if (Player(placed) is not { } player) return false;
        Flags = Flag.SetEnableStateToOppositeOfParent;
        Reference.SetTo(player);
        return true;
    }

    /// <summary>
    /// Fallout 3 and New Vegas share these classes, and a record doesn't know which of the two it is for. Its own FormKey and
    /// its links tell, once one of them names a plugin of either game. New Vegas goes first: it can have Fallout 3's plugins
    /// loaded beside its own
    /// </summary>
    private static FormKey? Player(IFallout3MajorRecordGetter placed)
    {
        var modKeys = placed.EnumerateFormLinks()
            .Select(link => link.FormKey.ModKey)
            .And(placed.FormKey.ModKey)
            .ToHashSet();
        foreach (var release in new[] { GameRelease.FalloutNV, GameRelease.Fallout3 })
        {
            var baseMasters = Implicits.Get(release).BaseMasters;
            if (baseMasters.Any(modKeys.Contains))
            {
                return new FormKey(baseMasters[0], Constants.Player.FormKey.ID);
            }
        }
        return null;
    }
}

// An object with an enable parent takes that parent's state, or the opposite of it, when the game has loaded it. Its own flag
// counts for nothing then (084238:FalloutNV.esm is not marked disabled and isn't there, because its parent 126F4E is), so to
// disable it takes another parent too
partial class PlacedObject
{
    /// <summary>
    /// Sets the Initially Disabled flag, and where there is an enable parent makes it the opposite of the player: with a parent
    /// the game doesn't go by the flag
    /// </summary>
    /// <returns>
    /// False where nothing was changed: for a deleted record, and for one with an enable parent when neither its FormKey nor a
    /// link of it names a plugin of Fallout 3 or New Vegas, as the two players' FormKeys differ
    /// </returns>
    public override bool Disable()
    {
        if (IsDeleted) return false;
        if (EnableParent != null && !EnableParent.TrySetToOppositeOfPlayer(this)) return false;
        return base.Disable();
    }
}

partial class PlacedNpc
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (IsDeleted) return false;
        if (EnableParent != null && !EnableParent.TrySetToOppositeOfPlayer(this)) return false;
        return base.Disable();
    }
}

partial class PlacedCreature
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (IsDeleted) return false;
        if (EnableParent != null && !EnableParent.TrySetToOppositeOfPlayer(this)) return false;
        return base.Disable();
    }
}

partial class PlacedGrenade
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (IsDeleted) return false;
        if (EnableParent != null && !EnableParent.TrySetToOppositeOfPlayer(this)) return false;
        return base.Disable();
    }
}

partial class PlacedMissile
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (IsDeleted) return false;
        if (EnableParent != null && !EnableParent.TrySetToOppositeOfPlayer(this)) return false;
        return base.Disable();
    }
}

partial class PlacedBeam
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (IsDeleted) return false;
        if (EnableParent != null && !EnableParent.TrySetToOppositeOfPlayer(this)) return false;
        return base.Disable();
    }
}
