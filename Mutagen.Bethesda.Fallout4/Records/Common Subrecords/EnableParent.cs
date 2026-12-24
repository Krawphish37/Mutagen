using Mutagen.Bethesda.Plugins;

namespace Mutagen.Bethesda.Fallout4;

public partial class EnableParent
{
    [Flags]
    public enum Flag
    {
        SetEnableStateToOppositeOfParent = 0x01,
        PopIn = 0x02,
    }

    /// <summary>
    /// Off for as long as the player is on, which is always: the parent that the installed plugins give an object to take it
    /// out of the game (49,104 of 205,312 enable parents)
    /// </summary>
    internal void SetToOppositeOfPlayer()
    {
        Flags = Flag.SetEnableStateToOppositeOfParent;
        Reference.SetTo(Constants.Player.Cast<IPlacedGetter>());
    }
}

// An object with an enable parent takes that parent's state, or the opposite of it, when the game has loaded it. Its own flag
// counts for nothing then, so to disable it takes another parent too
partial class PlacedObject
{
    /// <summary>
    /// Sets the Initially Disabled flag, and where there is an enable parent makes it the opposite of the player: with a parent
    /// the game doesn't go by the flag
    /// </summary>
    /// <returns>False for a deleted record, which stays as it is</returns>
    public override bool Disable()
    {
        if (!base.Disable()) return false;
        EnableParent?.SetToOppositeOfPlayer();
        return true;
    }
}

partial class PlacedNpc
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (!base.Disable()) return false;
        EnableParent?.SetToOppositeOfPlayer();
        return true;
    }
}

partial class APlacedTrap
{
    /// <inheritdoc cref="PlacedObject.Disable" />
    public override bool Disable()
    {
        if (!base.Disable()) return false;
        EnableParent?.SetToOppositeOfPlayer();
        return true;
    }
}
