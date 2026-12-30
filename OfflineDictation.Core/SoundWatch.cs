namespace OfflineDictation.Core;

/// <summary>A short sound with quiet on both sides, long enough for a word or two. In seconds since the start.</summary>
public sealed record ShortSound(double Start, double End, float[] Samples);

/// <summary>
/// Listens only to how loud it is. Loud means clearly above the room's own noise, so it also works beside a fan or a street.
/// It knows when somebody is speaking right now, which the speech model learns only later, and it keeps every short sound that stands alone.
/// </summary>
public sealed class SoundWatch
{
    private const int Frame = AudioTools.Rate / 50;
    private const double FrameSeconds = 0.02, Smooth = 0.4;
    /// <summary>Quiet this long ends a sound. Shorter gaps are inside words.</summary>
    private const int GapFrames = 11, ShortestFrames = 10, LongestFrames = 60, PadFrames = 8;
    // The room is as loud as the quietest moment of the last few seconds.
    private const int RoomBlock = 50, RoomBlocks = 6;

    private readonly List<float> _rest = [];
    private readonly Queue<double> _quietest = new();
    private readonly Queue<float[]> _before = new();
    private readonly List<float[]> _sound = [];
    private double _level, _blockLow = double.MaxValue, _voice;
    private int _inBlock, _loudInRow, _soundFrames;
    private long _frames, _soundStart;
    private bool _fresh = true, _alone;

    /// <summary>How long it has been quiet, in seconds.</summary>
    public double QuietFor { get; private set; }

    /// <summary>The short sounds since the last Forget.</summary>
    public List<ShortSound> Alone { get; } = [];

    public void Add(ReadOnlySpan<float> samples)
    {
        _rest.AddRange(samples);
        int at = 0;
        for (; at + Frame <= _rest.Count; at += Frame) Hear([.. _rest.GetRange(at, Frame)]);
        _rest.RemoveRange(0, at);
    }

    /// <summary>No more sound comes: a sound that has not ended yet ends here. The clock starts again, what is known about the room stays.</summary>
    public void End()
    {
        if (_soundFrames > 0) Close();
        _rest.Clear();
        _before.Clear();
        (_frames, _loudInRow, QuietFor) = (0, 0, 0);
    }

    private void Hear(float[] frame)
    {
        double sum = 0;
        foreach (float s in frame) sum += s * s;
        double now = Math.Sqrt(sum / frame.Length);
        _level = _fresh ? now : _level + Smooth * (now - _level);
        _fresh = false;

        _blockLow = Math.Min(_blockLow, _level);
        if (++_inBlock == RoomBlock)
        {
            _quietest.Enqueue(_blockLow);
            if (_quietest.Count > RoomBlocks) _quietest.Dequeue();
            (_inBlock, _blockLow) = (0, double.MaxValue);
        }
        double room = _quietest.Count > 0 ? Math.Min(_quietest.Min(), _blockLow) : _blockLow;
        // Slowly forgets a loud moment, so a voice that gets softer is still heard.
        _voice = Math.Max(_level, _voice * 0.9985);
        bool loud = _level > room * 1.35 + 0.1 * Math.Max(0, _voice - room) && _level > 0.0005;

        if (_soundFrames > 0) _sound.Add(frame);
        else
        {
            _before.Enqueue(frame);
            if (_before.Count > PadFrames) _before.Dequeue();
        }
        _loudInRow = loud ? _loudInRow + 1 : 0;
        // A click is shorter than any word.
        if (_loudInRow >= 3)
        {
            if (_soundFrames == 0)
            {
                _alone = QuietFor >= GapFrames * FrameSeconds || _frames < GapFrames;
                _soundStart = _frames - 2;
                _sound.AddRange(_before);
                _before.Clear();
            }
            QuietFor = 0;
        }
        else if (!loud) QuietFor += FrameSeconds;
        _frames++;
        if (_loudInRow >= 3) _soundFrames = (int)(_frames - _soundStart);
        else if (_soundFrames > 0 && QuietFor >= GapFrames * FrameSeconds - 1e-9) Close();
        // Longer than two words: only its end matters now.
        if (_soundFrames > LongestFrames) _sound.Clear();
    }

    private void Close()
    {
        if (_alone && _soundFrames is >= ShortestFrames and <= LongestFrames)
            Alone.Add(new(_soundStart * FrameSeconds, (_soundStart + _soundFrames) * FrameSeconds, [.. _sound.SelectMany(f => f)]));
        _sound.Clear();
        _soundFrames = 0;
    }
}
