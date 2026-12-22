namespace Mutagen.Bethesda.Fallout3;

public partial class WeatherSound
{
    // Numbered, not flags: files hold 0 to 3 only, 1 on rain, 2 on wind and 3 on thunder sounds (M99, M100, M102)
    public enum TypeEnum
    {
        Default = 0,
        Precipitation = 1,
        Wind = 2,
        Thunder = 3
    }
}
