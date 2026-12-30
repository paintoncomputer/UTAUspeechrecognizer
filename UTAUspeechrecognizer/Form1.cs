using NAudio.CoreAudioApi;
using NAudio.Wave;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using Rug.Osc;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vosk;
using static System.Net.Mime.MediaTypeNames;

namespace UTAUspeechrecognizer
{
    public partial class Form1 : Form
    {
        private IPAddress remoteAddress = IPAddress.Parse("127.0.0.1");
        private int remotePort = 9000;
        private int localPort = 0;
        private string result = "";
        private TextBox Box;
        private Model model;
        private string Docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"OpenUtau");
        private VoskRecognizer recognizer;
        private WasapiRecorder recorder;
        private FileSystemWatcher watcher;
        private List<KeyValuePair<string,string>> WordFile = new List<KeyValuePair<string, string>>();
        private int CurrentAudioChunk = 0;
        private List<KeyValuePair<string, TimeSpan>> LyricTime = new List<KeyValuePair<string, TimeSpan>>();
        private int CurrentLyricChunk = 0;
        private string SavedLyrics = string.Empty;
        private Stopwatch Runtime = Stopwatch.StartNew();
        private List<KeyValuePair<string, string>> DupeFile = new List<KeyValuePair<string, string>>();

        public List<string> FinalChunk = new List<string>();

        public Form1()
        {
            InitializeComponent();
            Box = textBox1;
            RunStuff();
            watcher = new FileSystemWatcher(Path.Combine(Docs, "Cache"), "*.wav")
            {
                NotifyFilter = NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            watcher.Created += ListenForFile;
        }
        private async void DisposeFile(object sender, StoppedEventArgs e, string f, WaveOut self, AudioFileReader audio,WaveOut other, AudioFileReader otheraudio)
        {
            await Task.Delay(25);
            self.PlaybackStopped -= (sender, ev) => DisposeFile(sender, ev, f, self, audio, other, otheraudio);
            audio.Dispose();
            audio = null;
            self.Dispose();
            self = null;
            otheraudio.Dispose();
            otheraudio = null;
            other.Dispose();
            other = null;
            int DupeCount = 0;
            DupeCount = WordFile.FindAll(kvp => kvp.Value == f).Count;
            if (WordFile.Count-1 >= CurrentAudioChunk)
            {
                if ((DupeCount == CurrentAudioChunk) && WordFile[CurrentAudioChunk].Value == f)
                {
                    await Task.Run(() =>
                    {
                        Task.Delay(150);
                        if (File.Exists(f)) File.Delete(f);
                    });
                }
                await Task.Delay(25);
                if (WordFile.Count-1 >= CurrentAudioChunk + 1) PlayNextFile(WordFile[CurrentAudioChunk+1].Value);
                else { CurrentAudioChunk = 0; CurrentLyricChunk = 0; LyricTime.Clear(); }
            }
            else { CurrentAudioChunk = 0; CurrentLyricChunk = 0; LyricTime.Clear(); }
        }
        private void PlayNextFile(string f)
        {
            CurrentAudioChunk += 1;
            if (!File.Exists(f)) return;
            var reader = new AudioFileReader(f);
            var selfreader = new AudioFileReader(f);
            var outputDevice = new WaveOut() { DeviceNumber = FindAudioCable() };
            outputDevice.Init(reader);
            outputDevice.Play();
            var selfDevice = new WaveOut();
            selfDevice.Init(selfreader);
            selfDevice.Play();
            selfDevice.PlaybackStopped += (sender, ev) => DisposeFile(sender, ev, f, selfDevice, selfreader,outputDevice,reader);
        }
        private async void ListenForFile(object sender, FileSystemEventArgs e)
        {
            await Task.Delay(25);
            if (!File.Exists(e.FullPath)) return;
            WordFile.Add(new KeyValuePair<string, string>(File.ReadAllText(Path.Combine(Path.Combine(Docs, "Plugins"), "Lyrics.txt")), e.FullPath));
            if (CurrentAudioChunk <= 0) PlayNextFile(e.FullPath);
        }

        public class JsonInfo
        {
            [JsonPropertyName("result")]
            public List<JsonProperties> result { get; set; }
            [JsonPropertyName("text")]
            public string text { get; set; }
            [JsonPropertyName("partial")]
            public string partial { get; set; }
        }
        public class JsonProperties
        {
            [JsonPropertyName("end")]
            public float end { get; set; }
            [JsonPropertyName("start")]
            public float start { get; set; }
        }
        public async void RunStuff()
        {
            OscSender sender = new OscSender(remoteAddress, localPort, remotePort);
            OscReceiver receiver = new OscReceiver(localPort + 1);
            receiver.Connect();
            sender.Connect();
            Vosk.Vosk.SetLogLevel(0);
            model = new Model(Path.Combine(Path.Combine(Docs, "Plugins"), "vosk-model-small-en-us-0.15"));
            recognizer = new VoskRecognizer(model, 48000.0f);
            //recognizer.SetWords(true);
            recorder = await new WasapiRecorderBuilder()
            .WithFormat(new WaveFormat(48000, 16, 1))
            .WithDefaultDeviceStreamRouting()
            .WithBufferLength(128)
            .BuildAsync();
            recorder.DataAvailable += (buffer, flags, devicePosition, qpcPosition) =>
            {
                byte[] data = buffer.ToArray();
                float[] floatSamples = new float[buffer.Length / 2];
                for (int index = 0; index < data.Length; index += 2)
                {
                    short sample = (short)((data[index + 1] << 8) | data[index + 0]);
                    float sample32 = sample / 32768f;
                    floatSamples[(int)Math.Round(index / 2f, MidpointRounding.AwayFromZero)] = sample32;
                    waveformPainter1.AddMax(sample32);
                }
                if (recognizer.AcceptWaveform(data, data.Length))
                {
                    result = recognizer.Result();
                }
                else
                {
                    result = recognizer.PartialResult();
                }
                var results = JsonSerializer.Deserialize<JsonInfo>(result);
                if (results.partial != null) SavedLyrics = results.partial;
                else { SavedLyrics = string.Empty; }
                if (results.text != null) SavedLyrics = results.text;
                if (SavedLyrics != string.Empty)
                {
                    string[] LyricChunks = ChunkUp(SavedLyrics);
                    for (int i = 0; i < LyricChunks.Length; i++)
                    {
                        if (LyricTime.Count - 1 < i) LyricTime.Add(new KeyValuePair<string, TimeSpan>(LyricChunks[i], Runtime.Elapsed));
                        if (CurrentLyricChunk != i) continue;
                        DupeFile.Clear();
                        int index = Math.Max(0,SavedLyrics.IndexOf(LyricChunks[i])-1);
                        DupeFile = WordFile.FindAll(kvp => kvp.Key.Take(index) == LyricChunks[i]);
                        if (DupeFile == null) break;
                        if (DupeFile.Count <= 0)
                        {
                            if (LyricTime[i].Key == LyricChunks[i])
                            {
                                if ((Runtime.Elapsed - LyricTime[i].Value) >= TimeSpan.FromMilliseconds(250))
                                {
                                    if (CurrentAudioChunk >= CurrentLyricChunk)
                                    {
                                        CurrentLyricChunk += 1;
                                        File.WriteAllText(Path.Combine(Path.Combine(Docs, "Plugins"), "Lyrics.txt"), LyricChunks[i]);
                                    }
                                }
                            }
                            else
                            {
                                LyricTime[i] = new KeyValuePair<string, TimeSpan>(LyricChunks[i], Runtime.Elapsed);
                            }
                        }
                        else
                        {
                            if (WordFile.Count > i)
                            WordFile[i] = new KeyValuePair<string, string>(SavedLyrics, DupeFile.First().Value);
                        }
                    }
                    Box.Invoke(new Action(() =>
                    {
                        Box.Text = SavedLyrics;
                    }));
                    sender.Send(new OscMessage("/chatbox/input", SavedLyrics, true, false));
                }
            };
            recorder.StartRecording();
            recorder.RecordingStopped += (s, e) =>
            {
                recorder.StartRecording();
            };
        }
        private string[] ChunkUp(string toChunk, int Words = 3)
        {
            var chunks = toChunk
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .Chunk(3)
                .Select(chunk => string.Join(" ", chunk))
                .ToList();
            return chunks.ToArray();
        }
        private int FindAudioCable()
        {
            for (int i = 0; i < WaveOut.DeviceCount; i++)
            {
                var caps = WaveOut.GetCapabilities(i);
                if (caps.ProductName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
