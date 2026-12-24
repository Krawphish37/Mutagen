namespace Mutagen.Bethesda.Fallout3;

public partial class Quest
{
    [Flags]
    public enum Flag
    {
        StartGameEnabled = 0x01,
        AllowRepeatedConversationTopics = 0x04,
        AllowRepeatedStages = 0x08,
        /// <summary>
        /// The quest's own note that it starts enabled, by the games' code. It goes with <see cref="StartGameEnabled"/> (on 541 of the
        /// 570 quests with either) and not with a default script delay: 264 of the 394 quests without it have no delay of their own,
        /// and 61 with it have one (00093C:GunRunnersArsenal.esm)
        /// </summary>
        StartsEnabled = 0x10,
    }
}
