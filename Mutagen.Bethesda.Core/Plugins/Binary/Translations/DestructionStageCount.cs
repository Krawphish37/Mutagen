namespace Mutagen.Bethesda.Plugins.Binary.Translations;

/// <summary>
/// The number of destruction stages in a DEST. Starfield's loader makes that many blank stages and takes a DSTD only when
/// its Index is below the number, so a stage at or past it stands in the file and is never used; New Vegas goes through
/// the stages up to it. Every installed record holds what is worked out here.
/// </summary>
internal static class DestructionStageCount
{
    /// <summary>
    /// The number of stages or the highest Index + 1, whichever is larger: with the middle one of three stages taken
    /// out, the last one keeps its Index of 2 and still wants a count of 3
    /// </summary>
    /// <param name="stages">The stages, in the order of the list</param>
    /// <param name="index">A stage's Index, or null for a stage without Data (Skyrim), whose DSTD is written blank</param>
    /// <exception cref="OverflowException">More than 255 stages: the count is one byte</exception>
    public static byte Get<TStage>(IReadOnlyList<TStage> stages, Func<TStage, byte?> index)
    {
        var count = stages.Count;
        if (count > byte.MaxValue)
        {
            throw new OverflowException($"DEST counts its destruction stages in one byte: {count} are more than the {byte.MaxValue} it has room for.");
        }
        foreach (var stage in stages)
        {
            if (index(stage) is { } i)
            {
                count = Math.Max(count, i + 1);
            }
        }
        // An Index of 255 asks for 256
        return (byte)Math.Min(count, byte.MaxValue);
    }
}
