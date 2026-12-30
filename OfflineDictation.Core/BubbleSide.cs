namespace OfflineDictation.Core;

/// <summary>Where the bubble is, as its distance from the right edge. The left side has its own value, so it stays left when the phone is turned.</summary>
public static class BubbleSide
{
    public const int LeftEdge = int.MaxValue;

    public static int X(int right, int width, int size, int margin) =>
        right == LeftEdge ? margin : Math.Clamp(width - right - size, 0, Math.Max(0, width - size));

    public static bool IsLeft(int right, int width, int size) => right > (width - size) / 2;
}
