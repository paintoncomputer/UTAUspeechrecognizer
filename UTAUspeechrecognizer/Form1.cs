using NAudio.CoreAudioApi;
using NAudio.Wave;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using Rug.Osc;
using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Timers;
using Vosk;
using static OpenUtau.Api.Phonemizer;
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
        private List<LyricChunkInfo> LyricChunk = new List<LyricChunkInfo>();
        private List<LyricChunkInfo> LastChunk = new List<LyricChunkInfo>();
        private int CurrentAudioChunk = 0;
        private int CurrentLyricChunk = 0;
        private string SavedLyrics = string.Empty;
        private Stopwatch Runtime = Stopwatch.StartNew();
        private bool CanQueue = true;
        private bool Cleared = false;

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
        private void DisposeFile(object sender, StoppedEventArgs e, string f, WaveOut self, AudioFileReader audio,WaveOut other, AudioFileReader otheraudio)
        {
            audio.Dispose();
            audio = null;
            self.Dispose();
            self = null;
            otheraudio.Dispose();
            otheraudio = null;
            other.Dispose();
            other = null;
            CanQueue = true;
            if (File.Exists(f))
            {
                File.Delete(f);
                Thread.Sleep(25);
            }
        }
        private void PlayFile(string f)
        {
                if (!File.Exists(f)) return;
                CurrentAudioChunk += 1;
            Thread.Sleep(25);
                var reader = new AudioFileReader(f);
                var selfreader = new AudioFileReader(f);
            reader.Position = 0;
            selfreader.Position = 0;
                var outputDevice = new WaveOut() { DeviceNumber = FindAudioCable() };
                outputDevice.Init(reader);
                outputDevice.Play();
                var selfDevice = new WaveOut();
                selfDevice.Init(selfreader);
                selfDevice.PlaybackStopped += (sender, ev) => DisposeFile(sender, ev, f, selfDevice, selfreader, outputDevice, reader);
                selfDevice.Play();
                return;
        }
        private void ListenForFile(object sender, FileSystemEventArgs e)
        {
            if (!File.Exists(@e.FullPath)) return;
            var Chunk = LyricChunk.Find(chunk => chunk.File == string.Empty);
            if (Chunk != null)
            {
                Chunk.File = @e.FullPath;
                Chunk.Queued = true;
            }
        }
        private void QueueLoop()
        {
            if (!CanQueue) return;
            List<LyricChunkInfo> Queuee = LyricChunk.FindAll(chunk => chunk.Queued == true).ToList();
            if (Queuee.Count > 0 && Queuee.First().File != string.Empty)
            {
                CanQueue = false;
                Queuee.First().Queued = false;
                PlayFile(Queuee.First().File);
            }
        }
        public class LyricChunkInfo
        {
            public string Lyric { get; set; }
            public TimeSpan Time { get; set; }
            public string File { get; set; }
            public bool Queued { get; set; }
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
        private bool IsPartial = true;
        private bool WasEmpty = false;
        private string LastLyrics = string.Empty;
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
                QueueLoop();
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
                if (results.partial != null & results.partial != string.Empty) {SavedLyrics = results.partial; IsPartial = true; }
                else WasEmpty = true;
                if (results.text != null & results.text != string.Empty) {SavedLyrics = results.text; IsPartial = false; }
                if (SavedLyrics != string.Empty)
                {
                    string[] LyricChunks = ChunkUp(SavedLyrics);
                    if (CurrentLyricChunk > LyricChunks.Length)
                    {
                        CurrentAudioChunk = 0;
                        CurrentLyricChunk = 0;
                        LyricChunk.Clear();
                    }
                    //if (WasEmpty & LastLyric != string.Empty & CurrentLyricChunk == 0) SavedLyrics = LastLyric + " " + SavedLyrics;
                    for (int i = 0; i < LyricChunks.Length; i++)
                    {
                        if (LyricChunk.Count <= i)
                        {
                            LyricChunkInfo ChunkVar = new LyricChunkInfo();
                            ChunkVar.Lyric = LyricChunks[i];
                            ChunkVar.Time = Runtime.Elapsed;
                            ChunkVar.File = string.Empty;
                            LyricChunk.Add(ChunkVar);
                        }
                        /*else if (LyricChunk.Count > i && LyricChunk.Count < i+1)
                        {
                            LyricChunkInfo ChunkVar = new LyricChunkInfo();
                            ChunkVar.Lyric = string.Empty;
                            ChunkVar.Time = Runtime.Elapsed;
                            ChunkVar.File = string.Empty;
                            ChunkVar.Queued = false;
                            LyricChunk.Add(ChunkVar);
                        }*/
                        if (CurrentLyricChunk != i) continue;
                        //else LyricChunk[i].Time = Runtime.Elapsed;
                        if (LyricChunk[i].Lyric == LyricChunks[i])
                        {
                            if ((IsPartial && LyricChunk.Count > i+1) || !IsPartial)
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
                            LyricChunk[i].Lyric = LyricChunks[i];
                            LyricChunk[i].Time = Runtime.Elapsed;
                        }
                    }
                    sender.Send(new OscMessage("/chatbox/input", SavedLyrics, true, false));
                }
                Box.Invoke(new Action(() =>
                {
                    Box.Text = SavedLyrics.ToString() + " " + LyricChunk.Count + " " + IsPartial + " A:" + CurrentAudioChunk + " L:" + CurrentLyricChunk + " " + CanQueue;
                }));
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
