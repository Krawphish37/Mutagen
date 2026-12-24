using System.Drawing;

namespace Mutagen.Bethesda.Skyrim;

public partial class WeatherColor
{
    /// <summary>
    /// White at every time of day: what a weather's WaterMultiplierColor starts with. The oldest weathers end in front of it
    /// (Skyrim.esm, 02E7AB); saved again in Update.esm that one has FF FF FF 00 there
    /// </summary>
    internal static WeatherColor White()
    {
        var white = Color.FromArgb(0, 255, 255, 255);
        return new WeatherColor()
        {
            Sunrise = white,
            Day = white,
            Sunset = white,
            Night = white,
        };
    }

    public Color this[TimeOfDay time]
    {
        get => time switch
        {
            TimeOfDay.Sunrise => this.Sunrise,
            TimeOfDay.Day => this.Day,
            TimeOfDay.Night => this.Night,
            TimeOfDay.Sunset => this.Sunset,
            _ => throw new NotImplementedException(),
        };

        set
        {
            switch (time)
            {
                case TimeOfDay.Sunrise:
                    this.Sunrise = value;
                    break;
                case TimeOfDay.Day:
                    this.Day = value;
                    break;
                case TimeOfDay.Sunset:
                    this.Sunset = value;
                    break;
                case TimeOfDay.Night:
                    this.Night = value;
                    break;
                default:
                    throw new NotImplementedException();
            }
        }
    }
}

public partial interface IWeatherColor
{
    new Color this[TimeOfDay time] { get; set; }
}

public partial interface IWeatherColorGetter
{
    Color this[TimeOfDay time] { get; }
}

partial class WeatherColorBinaryOverlay
{
    public Color this[TimeOfDay time] => time switch
    {
        TimeOfDay.Sunrise => this.Sunrise,
        TimeOfDay.Day => this.Day,
        TimeOfDay.Night => this.Night,
        TimeOfDay.Sunset => this.Sunset,
        _ => throw new NotImplementedException(),
    };
}