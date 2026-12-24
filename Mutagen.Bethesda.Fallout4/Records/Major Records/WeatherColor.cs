using System.Drawing;

namespace Mutagen.Bethesda.Fallout4;

public partial class WeatherColor
{
    /// <summary>White at every time of day: what a weather's WaterMultiplierColor and SunGlareColor start with</summary>
    internal static WeatherColor White()
    {
        var white = Color.FromArgb(0, 255, 255, 255);
        return new WeatherColor()
        {
            Sunrise = white,
            Day = white,
            Sunset = white,
            Night = white,
            EarlySunrise = white,
            LateSunrise = white,
            EarlySunset = white,
            LateSunset = white,
        };
    }
}
