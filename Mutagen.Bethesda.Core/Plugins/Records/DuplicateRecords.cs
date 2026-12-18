namespace Mutagen.Bethesda.Plugins.Records;

/// <summary>
/// Two records of one group that read as the same FormKey. A plugin can hold them: MissionsGalore.esm has GLOB 02000867
/// and GLOB 03000867, and with two masters both mean 000867:MissionsGalore.esm (an index past the master list is the
/// plugin itself). The game loads records in file order, so the later one is the form the game ends up with.<br/>
/// Mutagen reads such a plugin instead of throwing (DuplicateFormKeyOption.KeepLater): the group holds the later record
/// (lookups give what the game gives), and the earlier one is dropped. <see cref="Found"/> is told about each one.
/// </summary>
public static class DuplicateRecords
{
    /// <summary>
    /// Called for each record that another record of the same group replaced while reading (default: nothing)
    /// </summary>
    public static Action<string> Found { get; set; } = _ => { };

    /// <summary>
    /// The pairs already reported for one plugin read (an overlay reads a group again each time it is opened)
    /// </summary>
    internal sealed class Set
    {
        private readonly HashSet<(FormKey FormKey, Type GroupType)> _reported = new();

        public void Add(IMajorRecordGetter dropped, ModKey modKey, Type groupType)
        {
            lock (_reported)
            {
                if (!_reported.Add((dropped.FormKey, groupType))) return;
            }
            Found($"{modKey}: two {groupType.Name} records read as {dropped.FormKey} ({dropped.EditorID}); the later one is kept in the group, the earlier one is dropped");
        }
    }
}
