namespace Mutagen.Bethesda.Fallout4;

partial class Scene
{
    [Flags]
    public enum Flag
    {
        BeginOnQuestStart = 0x0001,
        /// <summary>
        /// By the game's code the quest stops with the scene, as Skyrim's list says. On 1,137 installed scenes
        /// (000046:ClassicSniper.esp), 974 of them the only one of their quest
        /// </summary>
        StopQuestOnEnd = 0x0002,
        ShowAllText = 0x0004,
        RepeatConditionsWhileTrue = 0x0008,
        Interruptable = 0x0010,
        /// <summary>On 4,477 of the 4,527 scenes with a player dialogue action (004E1E:Fallout4.esm)</summary>
        PlayerDialogue = 0x0020,
        PreventPlayerExitDialogue = 0x0040,
        /// <summary>On 1,021 scenes, 1,006 of them with a Radio action; 1,026 have one</summary>
        BroadcastScene = 0x0100,
        DisableDialogueCamera = 0x0800,
        NoFollowerIdleChatter = 0x1000,
    }
}

