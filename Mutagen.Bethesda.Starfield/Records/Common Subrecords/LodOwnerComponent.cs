namespace Mutagen.Bethesda.Starfield;

public partial class LodOwnerComponent
{
    /// <summary>
    /// What LODP holds: the game turns the number into its settings template name (+43C670)
    /// </summary>
    public enum SettingsTemplateTypeEnum
    {
        Reduction = 0,
        Impostor = 1,
        Remeshing = 2,
    }
}
