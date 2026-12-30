// Reads recordings on the computer with the app's own speech models and the app's own code, and counts mistakes. Docs: docs/models.md.
//   SpeechCheck <folder> <en|he> [old] [note] [noise=<dB below the voice>] [join=<clips>:<seconds of pause>] [take=<clips>] [show]
// The folder holds 16 kHz mono .wav files and expected.json: { "file.wav": "text as the app should write it" }.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using OfflineDictation.Core;
using SherpaOnnx;

Console.OutputEncoding = System.Text.Encoding.UTF8;
string folder = args[0], root = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
bool english = args[1] == "en", old = args.Contains("old"), note = args.Contains("note"), show = args.Contains("show");
string Option(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? otherwise;
double noise = double.Parse(Option("noise", "0"), CultureInfo.InvariantCulture);
string[] join = Option("join", "1:0").Split(':');
int together = int.Parse(join[0]), take = int.Parse(Option("take", "100000"));
double pause = double.Parse(join[1], CultureInfo.InvariantCulture);
while (!Directory.Exists(Path.Combine(root, "speech-files"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("speech-files");

string model = Path.Combine(root, english ? "speech-files/en-1" : "OfflineDictation.Android/Assets/he");
var c = new OnlineRecognizerConfig();
c.FeatConfig.SampleRate = AudioTools.Rate;
c.FeatConfig.FeatureDim = 80;
c.ModelConfig.Transducer.Encoder = Path.Combine(model, "encoder.int8.onnx");
c.ModelConfig.Transducer.Decoder = Path.Combine(model, "decoder.int8.onnx");
c.ModelConfig.Transducer.Joiner = Path.Combine(model, "joiner.int8.onnx");
c.ModelConfig.Tokens = Path.Combine(model, "tokens.txt");
c.ModelConfig.ModelType = english ? "" : "zipformer2";
c.ModelConfig.NumThreads = 2;
c.ModelConfig.Provider = "cpu";
c.DecodingMethod = "greedy_search";
c.EnableEndpoint = 1;
c.Rule1MinTrailingSilence = 2.4f;
c.Rule2MinTrailingSilence = 1.2f;
c.Rule3MinUtteranceLength = 600;
using var recognizer = new OnlineRecognizer(c);

var expected = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(folder, "expected.json")))!;
var jobs = expected.OrderBy(e => e.Key, StringComparer.Ordinal).Take(take).Chunk(together).ToList();
var lines = new ConcurrentBag<(string Name, string Line, int Wrong, int Words, bool Marks, int Extra, bool Clean)>();
var clock = Stopwatch.StartNew();
Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 8 }, job =>
{
    var random = new Random(1);
    var sound = new List<float>();
    foreach (var (file, _) in job)
    {
        sound.AddRange(Wav(Path.Combine(folder, file)));
        sound.AddRange(new float[(int)(pause * AudioTools.Rate)]);
    }
    if (noise > 0) AddNoise(sound, noise, random);
    using IStreamingRecognizer speech = old ? new Speech(recognizer) : new CarefulSpeech(new Speech(recognizer), findCommands: english && !note);
    int chunk = note ? AudioTools.Rate : AudioTools.Rate / 10;
    var draft = new Draft();
    string whole = "";
    for (int at = 0; at < sound.Count; at += chunk)
    {
        speech.Accept([.. sound.GetRange(at, Math.Min(chunk, sound.Count - at))]);
        if (!speech.IsEndpoint) continue;
        draft.Commit(speech.Text);
        whole += " " + speech.Text;
        speech.Reset();
    }
    string last = speech.Finish();
    draft.Commit(last);
    string got = note ? (whole + " " + last).Trim() : draft.Render(), want = string.Join(' ', job.Select(j => j.Value));
    string[] a = Plain(want), b = Plain(got);
    lines.Add((job[0].Key, $"{job[0].Key}: {got.Replace("\n", "⏎")}", Distance(a, b), a.Length, Marks(want) == Marks(got), Marks(got).Length, a.SequenceEqual(b)));
});
if (show) foreach (var line in lines.OrderBy(l => l.Name)) Console.WriteLine(line.Line);
foreach (var kind in lines.GroupBy(l => l.Name.Split('-')[0]).Where(g => g.Count() > 1 && show).OrderBy(g => g.Key))
    Console.WriteLine($"  {kind.Key}: marks right {kind.Count(l => l.Marks)}/{kind.Count()}");
Console.WriteLine($"{string.Join(' ', args.Skip(1))}: marks right {lines.Count(l => l.Marks)}/{lines.Count}, marks written {lines.Sum(l => l.Extra)}, word errors {100.0 * lines.Sum(l => l.Wrong) / lines.Sum(l => l.Words):0.0}% of {lines.Sum(l => l.Words)}, {clock.Elapsed.TotalSeconds:0} s");

static string Marks(string text) => string.Concat(text.Where(ch => "\n,?!;:".Contains(ch) || ch == '.'));
static string[] Plain(string text) => Regex.Replace(text.ToLowerInvariant(), @"[^\w\s']", " ").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

static int Distance(string[] a, string[] b)
{
    int[] row = [.. Enumerable.Range(0, b.Length + 1)];
    for (int i = 1; i <= a.Length; i++)
    {
        (int before, row[0]) = (row[0], i);
        for (int j = 1; j <= b.Length; j++) (before, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, before + (a[i - 1] == b[j - 1] ? 0 : 1)));
    }
    return row[^1];
}

static float[] Wav(string path)
{
    byte[] bytes = File.ReadAllBytes(path);
    int at = bytes.AsSpan().IndexOf("data"u8) + 8;
    var samples = new float[(bytes.Length - at) / 2];
    for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(bytes, at + 2 * i) / 32768f;
    return samples;
}

// Made-up room noise: soft and dull, and it swells a little, like a fan or a street.
static void AddNoise(List<float> sound, double decibel, Random random)
{
    double voice = Math.Sqrt(sound.Where(s => Math.Abs(s) > 0.01).Select(s => (double)s * s).DefaultIfEmpty(1e-4).Average()), level = voice * Math.Pow(10, -decibel / 20), low = 0;
    for (int i = 0; i < sound.Count; i++)
    {
        low += 0.15 * ((random.NextDouble() * 2 - 1) - low);
        sound[i] += (float)(low * level * 6 * (1 + 0.3 * Math.Sin(i / 9000.0)));
    }
}

/// <summary>The same as SpeechModel.Stream in the app.</summary>
sealed class Speech(OnlineRecognizer model) : ITimedRecognizer
{
    private OnlineStream _stream = model.CreateStream();
    private IReadOnlyList<TimedText>? _finished;
    private int _steps, _from;

    public string Text => model.GetResult(_stream).Text ?? "";
    public bool IsEndpoint => model.IsEndpoint(_stream);
    public IReadOnlyList<TimedText> Pieces => _finished ?? Read(_stream);

    public void Accept(float[] samples)
    {
        _finished = null;
        _stream.AcceptWaveform(AudioTools.Rate, samples);
        while (model.IsReady(_stream)) { model.Decode(_stream); _steps++; }
    }

    public void Reset()
    {
        model.Reset(_stream);
        _from = _steps;
    }

    public string Finish()
    {
        _stream.AcceptWaveform(AudioTools.Rate, new float[AudioTools.Rate * 3 / 2]);
        _stream.InputFinished();
        while (model.IsReady(_stream)) model.Decode(_stream);
        string text = Text;
        _finished = Read(_stream);
        _stream.Dispose();
        _stream = model.CreateStream();
        _steps = _from = 0;
        return text;
    }

    public string ReadAlone(float[] samples)
    {
        using var alone = model.CreateStream();
        alone.AcceptWaveform(AudioTools.Rate, [.. new float[AudioTools.Rate / 4], .. samples, .. new float[AudioTools.Rate * 3 / 2]]);
        alone.InputFinished();
        while (model.IsReady(alone)) model.Decode(alone);
        return model.GetResult(alone).Text ?? "";
    }

    private TimedText[] Read(OnlineStream stream)
    {
        var result = model.GetResult(stream);
        return result.Tokens.Length != result.Timestamps.Length ? [] : [.. result.Tokens.Zip(result.Timestamps, (text, at) => new TimedText(text, _from * 0.56 + at))];
    }

    public void Dispose() => _stream.Dispose();
}
