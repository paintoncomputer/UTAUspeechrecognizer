using NAudio.Wave;
using OpenUtau.Core;
using OpenUtau.Core.Format;
using Rug.Osc;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Vosk;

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
        private async void ListenForFile(object sender, FileSystemEventArgs e)
        {
            Thread.Sleep(25);
            if (!File.Exists(e.FullPath)) return;
                var reader = new AudioFileReader(e.FullPath);
                var selfreader = new AudioFileReader(e.FullPath);
                var outputDevice = new WaveOut() { DeviceNumber = FindAudioCable() };
                outputDevice.Init(reader);
                outputDevice.Play();
                var selfDevice = new WaveOut();
                selfDevice.Init(selfreader);
                selfDevice.Play();
            DirectoryInfo dir = new DirectoryInfo(Path.Combine(Docs, "Cache"));
            await Task.Run(() =>
            {
                foreach (FileInfo file in dir.EnumerateFiles())
                {
                    if (file.Name == e.Name & File.Exists(file.FullName)) continue;
                    try
                    {
                        file.Delete();
                        Task.Delay(25);
                    }
                    catch { }
                }
            });
        }

        public class JsonInfo
        {
            [JsonPropertyName("result")]
            public List<JsonProperties> result { get; set; }
            [JsonPropertyName("text")]
            public string text { get; set; }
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
                if (results.text != null)
                {
                    File.WriteAllText(Path.Combine(Path.Combine(Docs, "Plugins"), "Lyrics.txt"), results.text);
                    sender.Send(new OscMessage("/chatbox/input", results.text, true, false));
                    Box.Invoke(new Action(() =>
                    {
                        Box.Text = results.text;
                    }));
                }
            };
            recorder.StartRecording();
            recorder.RecordingStopped += (s, e) =>
            {
                recorder.StartRecording();
            };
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
