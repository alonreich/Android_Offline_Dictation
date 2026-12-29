namespace OfflineDictation.Core;

/// <summary>Volume of the key click in percent, on top of the phone's own system volume.</summary>
public static class ClickVolume
{
    public const int Default = 50;

    public static int Clamp(int percent) => Math.Clamp(percent, 0, 100);

    public static float Gain(int percent) => Clamp(percent) / 100f;

    public static string Label(int percent) => Clamp(percent) == 0 ? Words.Get("Off") : Clamp(percent) + "%";
}
