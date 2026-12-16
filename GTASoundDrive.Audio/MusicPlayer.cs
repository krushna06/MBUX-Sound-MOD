using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GTASoundDrive.Audio
{
                                                                                           
    public sealed class DspParams
    {
        public volatile float GainDb = -13f;
        public volatile float LowShelfDb = 0f;
        public volatile float MidPeakDb = 0f;
        public volatile float HighShelfDb = 0f;
        public volatile float LowpassHz = 20000f;
        public volatile float Width = 1f;
        public volatile float Fade = 0f;

                                                                                     
        public volatile float DrumsGain = 1f;
        public volatile float BassGain = 1f;
        public volatile float MusicGain = 1f;
        public volatile float VocalsGain = 1f;
        public volatile float FullGain = 1f;                         

                             
        public volatile float CompThresholdDb = -18f;
        public volatile float CompRatio = 2.0f;
        public volatile float ReverbMix = 0f;                     
        public volatile float Crossfeed = 0f;                          
        public volatile float DuckDb = 0f;                                    
        public volatile float DriveGainDb = 0f;
        public volatile float BrakeDuckDb = 0f;

                           
        public volatile float SideTilt = 0f;
        public volatile float PassPulse = 0f;                                       
        public volatile float EngineTexture = 0f;                            
        public volatile float RoadTexture = 0f;                           
        public volatile float WindTexture = 0f;                      
        public volatile float EngineHz = 60f;                                       

                                                                                               
        public volatile float SystemFade = 1f;
    }

    public sealed class TrackSource : IDisposable
    {
        private readonly AudioFileReader reader;
        private readonly ISampleProvider provider;

        private TrackSource(AudioFileReader r, ISampleProvider p)
        {
            reader = r;
            provider = p;
        }

        public static TrackSource Open(string path)
        {
            var reader = new AudioFileReader(path);
            ISampleProvider s = reader;

            if (reader.WaveFormat.Channels == 1)
                s = new MonoToStereoSampleProvider(s);
            else if (reader.WaveFormat.Channels != 2)
            {
                reader.Dispose();
                throw new NotSupportedException("Only mono/stereo supported.");
            }

            if (reader.WaveFormat.SampleRate != AdaptiveProcessor.Rate)
                s = new WdlResamplingSampleProvider(s, AdaptiveProcessor.Rate);

            return new TrackSource(reader, s);
        }

        public int Read(float[] buffer, int offset, int count)
        {
            return provider.Read(buffer, offset, count);
        }

        public void Dispose()
        {
            reader.Dispose();
        }
    }

    public sealed class StemBundle : IDisposable
    {
                                                                   
        public TrackSource Drums;
        public TrackSource Bass;
        public TrackSource Music;
        public TrackSource Vocals;
        public TrackSource Full;                           

        public string Name;
        public TrackAnalysis Analysis;

        public bool HasStems
        {
            get { return Drums != null || Bass != null || Music != null || Vocals != null; }
        }

        public void Dispose()
        {
            if (Drums != null) Drums.Dispose();
            if (Bass != null) Bass.Dispose();
            if (Music != null) Music.Dispose();
            if (Vocals != null) Vocals.Dispose();
            if (Full != null) Full.Dispose();
        }
    }

    public class MusicPlayer : IDisposable
    {
        private readonly List<string> tracks;
        private readonly string musicFolder;
        private readonly HashSet<string> prepStarted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object prepLock = new object();
        private int trackIndex = -1;

        private AdaptiveProcessor processor;
        private IWavePlayer outputDevice;
        private MMDevice renderDevice;
        private GameAudioMeter gameMeter;
        private bool wasapiOutput;
        private volatile string prepStatus = "";
        private Timer focusTimer;
        private volatile float focusFadeS = 1f;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        private volatile string currentTrackName = "";
        private volatile TrackAnalysis currentAnalysis = new TrackAnalysis();

        public DspParams Params { get; private set; }

        public string CurrentTrackName { get { return currentTrackName; } }
        public TrackAnalysis CurrentAnalysis { get { return currentAnalysis; } }
        public int TrackCount { get { return tracks.Count; } }
        public float CurrentFade { get { return processor != null ? processor.CurrentFade : 0f; } }
        public double CurrentTimeSec { get { return processor != null ? processor.CurrentTimeSec : 0.0; } }
        public string OutputMode { get { return wasapiOutput ? "WASAPI" : "WaveOut"; } }
        public string PrepStatus { get { return prepStatus; } }

        public bool GameNoiseAvailable { get { return gameMeter != null && gameMeter.IsCapturing; } }
        public double GameNoiseLowDb { get { return gameMeter != null ? gameMeter.LowDb : -120.0; } }
        public double GameNoiseMidDb { get { return gameMeter != null ? gameMeter.MidDb : -120.0; } }
        public double GameNoiseHighDb { get { return gameMeter != null ? gameMeter.HighDb : -120.0; } }

        public double OutputLowDb { get { return OutputBandDb(0, 1); } }
        public double OutputMidDb { get { return OutputBandDb(2, 4); } }
        public double OutputHighDb { get { return OutputBandDb(5, 5); } }

        private double OutputBandDb(int first, int last)
        {
            if (processor == null) return -120.0;
            float[] b = processor.OutputBandRms;
            double sum = 0;
            for (int i = first; i <= last && i < b.Length; i++) sum += b[i] * b[i];
            if (sum <= 1e-12) return -120.0;
            double db = 10 * Math.Log10(sum);
            return db < -120.0 ? -120.0 : db;
        }

        public bool IsPlaying
        {
            get { return outputDevice != null && outputDevice.PlaybackState == PlaybackState.Playing; }
        }

        public MusicPlayer(string musicFolder)
        {
            this.musicFolder = musicFolder;
            if (!Directory.Exists(musicFolder))
                throw new DirectoryNotFoundException("Music folder not found: " + musicFolder);

            tracks = new List<string>();
            RescanTracks();

            if (tracks.Count == 0)
                throw new Exception("No music files found. Drop .mp3/.wav files into " + musicFolder);

            Params = new DspParams();
            focusTimer = new Timer(FocusCheck, null, 150, 150);
        }

        private bool IsGameForeground()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return true;
                uint pid;
                GetWindowThreadProcessId(fg, out pid);
                if (pid == 0) return true;
                return pid == (uint)Process.GetCurrentProcess().Id;
            }
            catch
            {
                return true;
            }
        }

        private void FocusCheck(object state)
        {
            if (Params == null) return;
            bool focused = IsGameForeground();
            float target = focused ? 1f : 0f;
            focusFadeS += (target - focusFadeS) * 0.25f;
            Params.SystemFade = focusFadeS;

            if (!focused && focusFadeS < 0.01f) Pause();
        }

        public void RescanTracks()
        {
            var found = Directory.GetFiles(musicFolder)
                .Where(f => f.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                            f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f)
                .ToList();

                                                                                     
                                                                                         
            var stemRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "QuickStems", "stems", "htdemucs"
            };
            foreach (var dir in Directory.GetDirectories(musicFolder).OrderBy(d => d))
            {
                if (stemRoots.Contains(Path.GetFileName(dir))) continue;
                if (HasStemFiles(dir))
                {
                    string marker = dir + "\\.stemtrack";
                    if (!found.Contains(marker)) found.Add(marker);
                }
            }

            var merged = tracks.Concat(found).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f).ToList();
            tracks.Clear();
            tracks.AddRange(merged);
        }

        private static bool HasStemFiles(string dir)
        {
            return FindStem(dir, "drums") != null || FindStem(dir, "bass") != null ||
                   FindStem(dir, "other") != null || FindStem(dir, "vocals") != null ||
                   FindStem(dir, "music") != null;
        }

        private static string FindStem(string dir, string name)
        {
            foreach (var ext in new[] { ".wav", ".mp3", ".ogg", ".flac" })
            {
                string p = Path.Combine(dir, name + ext);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public void StartOrResume()
        {
                                                                                    
                                                                     
            if (!IsGameForeground()) return;

            if (outputDevice == null)
            {
                processor = new AdaptiveProcessor(Params, NextBundle);
                StartOutput();
                StartGameMeter();
                return;
            }

            if (outputDevice.PlaybackState != PlaybackState.Playing)
            {
                try { outputDevice.Play(); } catch { }
            }
        }

        private void StartOutput()
        {
                                                                                         
                                                                                 
            MMDevice device = null;
            WasapiOut wasapi = null;
            try
            {
                var enumerator = new MMDeviceEnumerator();
                device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                WaveFormat mix = device.AudioClient.MixFormat;

                ISampleProvider sp = processor;
                if (sp.WaveFormat.SampleRate != mix.SampleRate)
                    sp = new WdlResamplingSampleProvider(sp, mix.SampleRate);
                if (mix.Channels == 1 && sp.WaveFormat.Channels == 2)
                    sp = new StereoToMonoSampleProvider(sp);

                IWaveProvider wave = mix.Encoding == WaveFormatEncoding.IeeeFloat && mix.BitsPerSample == 32
                    ? (IWaveProvider)new SampleToWaveProvider(sp)
                    : (IWaveProvider)new SampleToWaveProvider16(sp);

                wasapi = new WasapiOut(device, AudioClientShareMode.Shared, true, 60);
                wasapi.Init(wave);
                wasapi.Play();
                outputDevice = wasapi;
                renderDevice = device;
                wasapiOutput = true;
                return;
            }
            catch
            {
                                                                                                   
                if (wasapi != null) { try { wasapi.Dispose(); } catch { } }
                if (device != null) { try { device.Dispose(); } catch { } }
            }

            var fallback = new WaveOutEvent
            {
                DesiredLatency = 60,
                NumberOfBuffers = 2
            };
            fallback.Init(new SampleToWaveProvider(processor));
            fallback.Play();
            outputDevice = fallback;
            renderDevice = null;
            wasapiOutput = false;
        }

        private void StartGameMeter()
        {
            if (gameMeter != null) return;
            try
            {
                gameMeter = new GameAudioMeter(renderDevice);
                gameMeter.Start(() => processor != null ? processor.OutputBandRms : null);
            }
            catch
            {
                gameMeter = null;
            }
        }

        private void QueueStemPrep(string file, string name, string dir)
        {
            lock (prepLock)
            {
                if (prepStarted.Contains(file)) return;
                prepStarted.Add(file);
            }

            string outDir = Path.Combine(dir, "QuickStems", name);
            prepStatus = "preparing stems: " + name;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                try { ok = StemPrep.PrepareTrack(file, outDir); }
                catch { }
                prepStatus = ok ? (name + ": stems ready") : "";
            });
        }

        public void Pause()
        {
            if (outputDevice != null && outputDevice.PlaybackState == PlaybackState.Playing)
                outputDevice.Pause();
        }

        public void SkipTrack()
        {
            try { RescanTracks(); } catch { }
            if (processor != null) processor.RequestSkip();
        }

                                                                    
        private StemBundle NextBundle()
        {
            try { RescanTracks(); } catch { }
            for (int tries = 0; tries < tracks.Count; tries++)
            {
                trackIndex = (trackIndex + 1) % tracks.Count;
                try
                {
                    string entry = tracks[trackIndex];
                    StemBundle b;
                    if (entry.EndsWith(".stemtrack", StringComparison.OrdinalIgnoreCase))
                        b = OpenStemFolder(Path.GetDirectoryName(entry));
                    else
                        b = OpenTrack(entry);

                    currentTrackName = b.Name;
                    currentAnalysis = b.Analysis ?? new TrackAnalysis();
                    return b;
                }
                catch {                                         }
            }
            return null;
        }

        private StemBundle OpenTrack(string path)
        {
            var b = new StemBundle();
            b.Name = Path.GetFileNameWithoutExtension(path);

                                                                                  
                                                                                             
            string dir = Path.GetDirectoryName(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string[] roots = { "", "QuickStems", "stems", "htdemucs" };
            string stemDir = null;
            foreach (string root in roots)
            {
                string candidate = string.IsNullOrEmpty(root)
                    ? Path.Combine(dir, name)
                    : Path.Combine(dir, root, name);
                if (HasStemFiles(candidate)) { stemDir = candidate; break; }
            }

            if (stemDir != null && HasStemFiles(stemDir))
            {
                b.Drums = TryOpen(FindStem(stemDir, "drums"));
                b.Bass = TryOpen(FindStem(stemDir, "bass"));
                b.Music = TryOpen(FindStem(stemDir, "other")) ?? TryOpen(FindStem(stemDir, "music"));
                b.Vocals = TryOpen(FindStem(stemDir, "vocals"));
            }
            else
            {
                                                                                            
                                                                                            
                QueueStemPrep(path, name, dir);
            }

                                                                                 
            b.Full = TrackSource.Open(path);
            b.Analysis = TrackAnalysis.LoadOrAnalyze(path);
            return b;
        }

        private StemBundle OpenStemFolder(string dir)
        {
            var b = new StemBundle();
            b.Name = Path.GetFileName(dir);
            b.Drums = TryOpen(FindStem(dir, "drums"));
            b.Bass = TryOpen(FindStem(dir, "bass"));
            b.Music = TryOpen(FindStem(dir, "other")) ?? TryOpen(FindStem(dir, "music"));
            b.Vocals = TryOpen(FindStem(dir, "vocals"));
                                                                  
            string analysisSource = FindStem(dir, "other") ?? FindStem(dir, "music") ?? FindStem(dir, "bass") ?? FindStem(dir, "drums") ?? FindStem(dir, "vocals");
            if (analysisSource != null) b.Analysis = TrackAnalysis.LoadOrAnalyze(analysisSource);
            else b.Analysis = new TrackAnalysis();
            return b;
        }

        private static TrackSource TryOpen(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { return TrackSource.Open(path); } catch { return null; }
        }

        public void Stop()
        {
            if (focusTimer != null)
            {
                focusTimer.Dispose();
                focusTimer = null;
            }
            if (gameMeter != null)
            {
                gameMeter.Dispose();
                gameMeter = null;
            }
            if (outputDevice != null)
            {
                try { outputDevice.Stop(); } catch { }
                try { outputDevice.Dispose(); } catch { }
                outputDevice = null;
            }
            if (processor != null)
            {
                processor.Dispose();
                processor = null;
            }
            if (renderDevice != null)
            {
                try { renderDevice.Dispose(); } catch { }
                renderDevice = null;
            }
            wasapiOutput = false;
            trackIndex = -1;
        }

        public void Dispose() { Stop(); }
    }
}
