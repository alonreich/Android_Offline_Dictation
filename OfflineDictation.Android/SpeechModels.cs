using Android.Content;
using OfflineDictation.Core;
using SherpaOnnx;

namespace OfflineDictation.Droid;

internal sealed class SpeechModels(Context context)
{
    private readonly SpeechModel _hebrew = new(context, SpeechLanguage.Hebrew), _english = new(context, SpeechLanguage.English);

    /// <summary>While the phone is locked, models are freed within seconds instead of minutes.</summary>
    public bool Locked
    {
        set
        {
            _hebrew.Hurry(value);
            _english.Hurry(value);
        }
    }

    /// <param name="commands">Look for spoken commands that the English model took for punctuation. Not for voice notes: those keep the model's own.</param>
    public IStreamingRecognizer Open(SpeechLanguage language, bool commands)
    {
        // Threads made by the engine copy this setting, so the screen always goes first.
        Android.OS.Process.SetThreadPriority((Android.OS.ThreadPriority)4);
        return new CarefulSpeech((language == SpeechLanguage.Hebrew ? _hebrew : _english).Open(), commands && language == SpeechLanguage.English);
    }

    /// <summary>The detector mixes Hebrew up with Arabic and others, but not with English, so anything else counts as Hebrew.</summary>
    public SpeechLanguage Detect(float[] samples)
    {
        if (!CanDetect || !IsInstalled(SpeechLanguage.English)) return SpeechLanguage.Hebrew;
        var c = new SpokenLanguageIdentificationConfig { NumThreads = 4, Provider = "cpu" };
        c.Whisper.Encoder = Path.Combine(DetectorFolder, "encoder.int8.onnx");
        c.Whisper.Decoder = Path.Combine(DetectorFolder, "decoder.int8.onnx");
        using var detector = new SpokenLanguageIdentification(c);
        using var stream = detector.CreateStream();
        stream.AcceptWaveform(MicSource.Rate, samples);
        return detector.Compute(stream).Lang == "en" ? SpeechLanguage.English : SpeechLanguage.Hebrew;
    }

    public bool CanDetect => File.Exists(Path.Combine(DetectorFolder, "encoder.int8.onnx")) && File.Exists(Path.Combine(DetectorFolder, "decoder.int8.onnx"));

    private string DetectorFolder => Path.Combine(context.GetExternalFilesDir(null)!.AbsolutePath, "lang-1");

    public bool IsInstalled(SpeechLanguage language) => language == SpeechLanguage.Hebrew || _english.HasFiles;
}

/// <summary>Loads one language when needed and frees it two minutes after its last use.</summary>
internal sealed class SpeechModel(Context context, SpeechLanguage language)
{
    private static readonly string[] Files = ["encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt"];
    private readonly Lock _lock = new();
    private OnlineRecognizer? _model;
    private int _users, _generation;
    private volatile bool _hurry;

    public ITimedRecognizer Open()
    {
        lock (_lock)
        {
            _model ??= Load();
            _users++;
            _generation++;
            return new Stream(this, _model);
        }
    }

    public void Hurry(bool on)
    {
        _hurry = on;
        if (!on) return;
        // No lock here: this runs on the screen thread, and a loading model holds the lock for seconds.
        _ = UnloadWhenIdle(Volatile.Read(ref _generation));
    }

    private void Release()
    {
        int generation;
        lock (_lock)
        {
            _users--;
            generation = _generation;
        }
        _ = UnloadWhenIdle(generation);
    }

    private async Task UnloadWhenIdle(int generation)
    {
        await Task.Delay(_hurry ? TimeSpan.FromSeconds(3) : TimeSpan.FromMinutes(2)).ConfigureAwait(false);
        lock (_lock)
        {
            if (_users != 0 || generation != _generation) return;
            _model?.Dispose();
            _model = null;
        }
    }

    // English is too big to ship inside the app, so its files are copied to the phone separately.
    private string Folder => language == SpeechLanguage.Hebrew
        ? Path.Combine(context.FilesDir!.AbsolutePath, "he-1")
        : Path.Combine(context.GetExternalFilesDir(null)!.AbsolutePath, "en-1");

    public bool HasFiles => Files.All(f => File.Exists(Path.Combine(Folder, f)));

    private void Unpack(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (string file in Files)
        {
            string target = Path.Combine(folder, file);
            if (File.Exists(target)) continue;
            using (var from = context.Assets!.Open("he/" + file))
            using (var to = File.Create(target + ".tmp")) from.CopyTo(to);
            File.Move(target + ".tmp", target, true);
        }
    }

    private OnlineRecognizer Load()
    {
        string folder = Folder;
        if (language == SpeechLanguage.Hebrew) Unpack(folder);
        else if (!HasFiles) throw new FileNotFoundException("The English model is missing.");
        var c = new OnlineRecognizerConfig();
        c.FeatConfig.SampleRate = MicSource.Rate;
        c.FeatConfig.FeatureDim = 80;
        c.ModelConfig.Transducer.Encoder = Path.Combine(folder, Files[0]);
        c.ModelConfig.Transducer.Decoder = Path.Combine(folder, Files[1]);
        c.ModelConfig.Transducer.Joiner = Path.Combine(folder, Files[2]);
        c.ModelConfig.Tokens = Path.Combine(folder, Files[3]);
        c.ModelConfig.ModelType = language == SpeechLanguage.Hebrew ? "zipformer2" : "";
        c.ModelConfig.NumThreads = 2;
        c.ModelConfig.Provider = "cpu";
        c.DecodingMethod = "greedy_search";
        c.EnableEndpoint = 1;
        c.Rule1MinTrailingSilence = 2.4f;
        c.Rule2MinTrailingSilence = 1.2f;
        c.Rule3MinUtteranceLength = 600;
        return new OnlineRecognizer(c);
    }

    private sealed class Stream(SpeechModel owner, OnlineRecognizer model) : ITimedRecognizer
    {
        /// <summary>The English model hears this much with every step. Its times start again at each Reset, so the steps are counted.</summary>
        private const double StepSeconds = 0.56;
        private OnlineStream _stream = model.CreateStream();
        private IReadOnlyList<TimedText>? _finished;
        private int _steps, _from;

        public string Text => model.GetResult(_stream).Text ?? "";
        public bool IsEndpoint => model.IsEndpoint(_stream);
        public IReadOnlyList<TimedText> Pieces => _finished ?? Read();

        public void Reset()
        {
            model.Reset(_stream);
            _from = _steps;
        }

        public void Accept(float[] samples)
        {
            _finished = null;
            _stream.AcceptWaveform(MicSource.Rate, samples);
            Decode();
        }

        public string Finish()
        {
            _stream.AcceptWaveform(MicSource.Rate, new float[MicSource.Rate * 3 / 2]);
            _stream.InputFinished();
            Decode();
            string text = Text;
            _finished = Read();
            _stream.Dispose();
            _stream = model.CreateStream();
            _steps = _from = 0;
            return text;
        }

        public string ReadAlone(float[] samples)
        {
            using var alone = model.CreateStream();
            alone.AcceptWaveform(MicSource.Rate, [.. new float[MicSource.Rate / 4], .. samples, .. new float[MicSource.Rate * 3 / 2]]);
            alone.InputFinished();
            while (model.IsReady(alone)) model.Decode(alone);
            return model.GetResult(alone).Text ?? "";
        }

        private TimedText[] Read()
        {
            var result = model.GetResult(_stream);
            return result.Tokens.Length != result.Timestamps.Length ? [] : [.. result.Tokens.Zip(result.Timestamps, (text, at) => new TimedText(text, _from * StepSeconds + at))];
        }

        public void Dispose()
        {
            _stream.Dispose();
            owner.Release();
        }

        private void Decode()
        {
            while (model.IsReady(_stream))
            {
                model.Decode(_stream);
                _steps++;
            }
        }
    }
}
