using System;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using GTASoundDrive.Audio;

namespace GTASoundDrive.Audio
{
    public static class StemPrep
    {
        public static int Run(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("Usage: StemPrep.exe <music folder> [track.mp3 ...]");
                Console.WriteLine("Writes <music folder>\\QuickStems\\<track>\\{drums,bass,music,vocals}.wav");
                return 1;
            }

            string folder = args[0];
            if (!Directory.Exists(folder))
            {
                Console.Error.WriteLine("Music folder not found: " + folder);
                return 1;
            }

            string[] files;
            if (args.Length > 1)
            {
                files = new string[args.Length - 1];
                Array.Copy(args, 1, files, 0, files.Length);
            }
            else
            {
                files = Directory.GetFiles(folder, "*.mp3");
            }

            string outRoot = Path.Combine(folder, "QuickStems");
            Directory.CreateDirectory(outRoot);

            foreach (string file in files)
            {
                string name = Path.GetFileNameWithoutExtension(file);
                string outDir = Path.Combine(outRoot, name);
                Directory.CreateDirectory(outDir);
                Console.WriteLine("Processing " + name + "...");
                try { SplitOne(file, outDir); }
                catch (Exception ex) { Console.Error.WriteLine("  failed: " + ex.Message); }
            }
            Console.WriteLine("Done.");
            return 0;
        }

                     
                                                                                         
                                                                              
                      
        public static bool PrepareTrack(string input, string outDir)
        {
            try
            {
                Directory.CreateDirectory(outDir);
                SplitOne(input, outDir);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void SplitOne(string input, string outDir)
        {
                                                                                      
                                                                                    
            float[] pcm;
            using (var reader = new AudioFileReader(input))
            {
                ISampleProvider s = reader;
                if (reader.WaveFormat.Channels == 1) s = new MonoToStereoSampleProvider(s);
                else if (reader.WaveFormat.Channels != 2) throw new NotSupportedException("Mono/stereo only");
                if (s.WaveFormat.SampleRate != AdaptiveProcessor.Rate)
                    s = new WdlResamplingSampleProvider(s, AdaptiveProcessor.Rate);

                long totalSamples = (long)Math.Ceiling(reader.TotalTime.TotalSeconds * AdaptiveProcessor.Rate);
                if (totalSamples <= 0) totalSamples = s.WaveFormat.SampleRate * 60 * 10;
                int cap = (int)Math.Min(totalSamples + s.WaveFormat.SampleRate, s.WaveFormat.SampleRate * 60L * 10L);
                pcm = new float[cap * 2];
                int pos = 0;
                while (pos < pcm.Length)
                {
                    int n = Math.Min(65536, pcm.Length - pos);
                    int got = s.Read(pcm, pos, n);
                    if (got <= 0) break;
                    pos += got;
                                                                                                       
                    if (got > 2048)
                    {
                        bool allZero = true;
                        for (int j = pos - got; j < pos; j += 97)
                        {
                            if (Math.Abs(pcm[j]) > 1e-8f) { allZero = false; break; }
                        }
                        if (allZero) { pos -= got; break; }
                    }
                }
                pcm = Trim(pcm, pos);
            }

            int frames = pcm.Length / 2;
            var bass = new float[pcm.Length];
            var drums = new float[pcm.Length];
            var music = new float[pcm.Length];
            var vocals = new float[pcm.Length];

                                                                                                
            for (int ch = 0; ch < 2; ch++)
            {
                var bassLp = new SimpleFilter(); bassLp.LowPass(AdaptiveProcessor.Rate, 180, 0.707);
                var drumHp = new SimpleFilter(); drumHp.HighPass(AdaptiveProcessor.Rate, 140, 0.707);
                var drumLp = new SimpleFilter(); drumLp.LowPass(AdaptiveProcessor.Rate, 2500, 0.707);
                var musicHp = new SimpleFilter(); musicHp.HighPass(AdaptiveProcessor.Rate, 200, 0.707);
                var musicLp = new SimpleFilter(); musicLp.LowPass(AdaptiveProcessor.Rate, 4000, 0.707);
                var vocalHp = new SimpleFilter(); vocalHp.HighPass(AdaptiveProcessor.Rate, 1800, 0.707);

                for (int i = 0; i < frames; i++)
                {
                    int idx = i * 2 + ch;
                    double x = pcm[idx];
                    bass[idx] = (float)(bassLp.Process(x, ch) * 1.20);
                    double mid = drumHp.Process(x, ch);
                    drums[idx] = (float)(drumLp.Process(mid, ch) * 0.85);
                    double band = musicHp.Process(x, ch);
                    music[idx] = (float)(musicLp.Process(band, ch) * 0.75);
                    vocals[idx] = (float)(vocalHp.Process(x, ch) * 0.65);
                }
            }

            WriteWav(Path.Combine(outDir, "bass.wav"), bass);
            WriteWav(Path.Combine(outDir, "drums.wav"), drums);
            WriteWav(Path.Combine(outDir, "music.wav"), music);
            WriteWav(Path.Combine(outDir, "vocals.wav"), vocals);
        }

        private static float[] Trim(float[] src, int used)
        {
            if (used >= src.Length) return src;
            var dst = new float[used];
            Array.Copy(src, dst, used);
            return dst;
        }

        private static void WriteWav(string path, float[] samples)
        {
                                                                                             
            var fmt = new WaveFormat(AdaptiveProcessor.Rate, 16, 2);
            using (var writer = new WaveFileWriter(path, fmt))
            {
                var block = new short[8192];
                for (int i = 0; i < samples.Length; i += block.Length)
                {
                    int n = Math.Min(block.Length, samples.Length - i);
                    for (int j = 0; j < n; j++)
                    {
                        double x = samples[i + j];
                        if (x > 1.0) x = 1.0;
                        else if (x < -1.0) x = -1.0;
                        block[j] = (short)Math.Round(x * 32767.0);
                    }
                    writer.WriteSamples(block, 0, n);
                }
            }
        }

                                                                               
        private sealed class SimpleFilter
        {
            double b0 = 1, b1, b2, a1, a2;
            readonly double[] z1 = new double[2], z2 = new double[2];

            public void LowPass(double fs, double f0, double q)
            {
                double w = 2 * Math.PI * f0 / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
                Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al);
            }
            public void HighPass(double fs, double f0, double q)
            {
                double w = 2 * Math.PI * f0 / fs, c = Math.Cos(w), al = Math.Sin(w) / (2 * q);
                Set((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al);
            }
            private void Set(double nb0, double nb1, double nb2, double na0, double na1, double na2)
            {
                b0 = nb0 / na0; b1 = nb1 / na0; b2 = nb2 / na0; a1 = na1 / na0; a2 = na2 / na0;
            }
            public double Process(double x, int ch)
            {
                double y = b0 * x + z1[ch];
                z1[ch] = b1 * x - a1 * y + z2[ch];
                z2[ch] = b2 * x - a2 * y;
                return y;
            }
        }
    }
}
