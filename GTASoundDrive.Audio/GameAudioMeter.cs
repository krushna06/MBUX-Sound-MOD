using System;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GTASoundDrive.Audio
{        
    public sealed class GameAudioMeter : IDisposable
    {
        private const int Bands = 6;
        private static readonly double[] BandFreq = { 80, 200, 500, 1200, 3000, 8000 };
        private static readonly double[] BandQ = { 0.7, 0.9, 1.0, 1.0, 1.0, 0.8 };

        private readonly WasapiLoopbackCapture capture;
        private readonly Biquad[] bp = new Biquad[Bands];
        private readonly double[] bandEnv = new double[Bands];
        private readonly double[] residual = new double[Bands];
        private readonly object sync = new object();

        private Func<float[]> selfBands;
        private int sampleRate, channels, bits;
        private WaveFormatEncoding encoding;
        private bool filtersReady, capturing, disposed;

        public bool IsCapturing { get { return capturing; } }
        public double LowDb { get; private set; }
        public double MidDb { get; private set; }
        public double HighDb { get; private set; }

                                                                                                                   
        public double SelfGain = 0.92;

        public GameAudioMeter(MMDevice renderDevice)
        {
            MMDevice device = renderDevice;
            if (device == null)
            {
                var enumerator = new MMDeviceEnumerator();
                device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }

            capture = new WasapiLoopbackCapture(device);
            capture.DataAvailable += OnDataAvailable;
        }

        public void Start(Func<float[]> outputBandProvider)
        {
            if (disposed || capturing) return;
            selfBands = outputBandProvider;
            try
            {
                capture.StartRecording();
                capturing = true;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void EnsureFilters(WaveFormat f)
        {
            if (filtersReady && f.SampleRate == sampleRate && f.Channels == channels &&
                f.BitsPerSample == bits && f.Encoding == encoding) return;

            sampleRate = f.SampleRate;
            channels = f.Channels;
            bits = f.BitsPerSample;
            encoding = f.Encoding;
            for (int i = 0; i < Bands; i++)
            {
                bp[i] = new Biquad();
                bp[i].BandPass(sampleRate, BandFreq[i], BandQ[i]);
                bandEnv[i] = 0;
                residual[i] = 0;
            }
            filtersReady = true;
        }

        private void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            if (disposed || e == null || e.BytesRecorded <= 0) return;
            try
            {
                WaveFormat f = capture.WaveFormat;
                EnsureFilters(f);

                int bytesPerSample = Math.Max(1, bits / 8);
                int frameBytes = Math.Max(1, f.BlockAlign > 0 ? f.BlockAlign : channels * bytesPerSample);
                int frames = e.BytesRecorded / frameBytes;
                if (frames <= 0) return;

                for (int n = 0; n < frames; n++)
                {
                    int frameOffset = n * frameBytes;
                    double mono = 0;
                    int validChannels = 0;
                    for (int ch = 0; ch < Math.Min(channels, 2); ch++)
                    {
                        int p = frameOffset + ch * bytesPerSample;
                        if (p + bytesPerSample > e.BytesRecorded) break;
                        double v;
                        if (!TryReadSample(e.Buffer, p, bits, encoding, out v)) continue;
                        mono += v;
                        validChannels++;
                    }
                    if (validChannels == 0) continue;
                    mono /= validChannels;

                    for (int b = 0; b < Bands; b++)
                    {
                        double y = bp[b].Process(mono, 0);
                        double energy = y * y;
                        double c = energy > bandEnv[b] ? 0.995 : 0.9995;
                        bandEnv[b] = c * bandEnv[b] + (1 - c) * energy;
                    }
                }

                float[] self = null;
                try { self = selfBands != null ? selfBands() : null; } catch { }

                lock (sync)
                {
                    for (int b = 0; b < Bands; b++)
                    {
                        double total = Math.Sqrt(Math.Max(0, bandEnv[b]));
                        double mine = 0;
                        if (self != null && b < self.Length && self[b] > 0)
                            mine = self[b] * SelfGain;
                        double gameRms = Math.Sqrt(Math.Max(0, total * total - mine * mine));
                        residual[b] += (gameRms - residual[b]) * 0.18;
                    }

                    LowDb = ToDb(Math.Sqrt(residual[0] * residual[0] + residual[1] * residual[1]));
                    MidDb = ToDb(Math.Sqrt(residual[2] * residual[2] + residual[3] * residual[3] +
                                            residual[4] * residual[4]));
                    HighDb = ToDb(residual[5]);
                }
            }
            catch
            {
                                                                   
            }
        }

        private static bool TryReadSample(byte[] buffer, int offset, int bits, WaveFormatEncoding encoding, out double value)
        {
            value = 0;
            try
            {
                if (encoding == WaveFormatEncoding.IeeeFloat && bits == 32)
                {
                    value = BitConverter.ToSingle(buffer, offset);
                    return true;
                }
                if (bits == 16)
                {
                    value = BitConverter.ToInt16(buffer, offset) / 32768.0;
                    return true;
                }
                if (bits == 32)
                {
                    value = BitConverter.ToInt32(buffer, offset) / 2147483648.0;
                    return true;
                }
                if (bits == 24)
                {
                    int v = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
                    if ((v & 0x800000) != 0) v |= unchecked((int)0xFF000000);
                    value = v / 8388608.0;
                    return true;
                }
                if (bits == 8)
                {
                    value = (buffer[offset] - 128) / 128.0;
                    return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static double ToDb(double rms)
        {
            if (rms <= 1e-9) return -120.0;
            double db = 20 * Math.Log10(rms);
            return db < -120.0 ? -120.0 : db;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (capture != null)
            {
                try
                {
                    capture.DataAvailable -= OnDataAvailable;
                    if (capturing) capture.StopRecording();
                    capture.Dispose();
                }
                catch { }
            }
            capturing = false;
            selfBands = null;
        }
    }
}
