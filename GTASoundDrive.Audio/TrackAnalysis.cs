using System;
using System.IO;
using System.Globalization;
using System.Text;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace GTASoundDrive.Audio
{
    public sealed class TrackAnalysis
    {
        public float LoudnessDb = -14f;                                                              
        public float Bpm = 0f;                         
        public float FirstBeatSec = 0f;                         
        public float BeatConfidence = 0f;

        public double BeatIntervalSec { get { return Bpm > 0 ? 60.0 / Bpm : 0.5; } }

                                                                                                   
        public double NextBeat(double timeSec, int beatsPerBar)
        {
            double interval = BeatIntervalSec * Math.Max(1, beatsPerBar);
            if (interval <= 0.001) return timeSec;
            double t = timeSec - FirstBeatSec;
            double n = Math.Ceiling(t / interval);
            double next = FirstBeatSec + n * interval;
            if (next < timeSec + 0.01) next += interval;
            return next;
        }

                                                              
        public double BeatPhase(double timeSec)
        {
            double interval = BeatIntervalSec;
            if (interval <= 0.001) return 0;
            double t = timeSec - FirstBeatSec;
            double p = (t % interval) / interval;
            if (p < 0) p += 1;
            return p;
        }

        public static TrackAnalysis LoadOrAnalyze(string audioPath)
        {
                                                                          
                                                               
            try { return Analyze(audioPath); }
            catch { return new TrackAnalysis(); }
        }

        public static TrackAnalysis Analyze(string audioPath)
        {
            var a = new TrackAnalysis();
            using (var reader = new AudioFileReader(audioPath))
            {
                ISampleProvider s = reader;
                if (reader.WaveFormat.Channels > 1)
                    s = new StereoToMonoSampleProvider(s) { LeftVolume = 0.5f, RightVolume = 0.5f };
                if (s.WaveFormat.SampleRate != 22050)
                    s = new WdlResamplingSampleProvider(s, 22050);

                                                                                             
                int maxSamples = 22050 * 90;
                var buf = new float[22050];
                                                                                      
                double sumSq = 0;
                long count = 0;

                int hop = 1024;                  
                int envCap = (maxSamples / hop) + 2;
                var env = new float[envCap];
                int envCount = 0;
                double blockSq = 0;
                int blockN = 0;

                while (count < maxSamples)
                {
                    int want = buf.Length;
                    if (count + want > maxSamples) want = (int)(maxSamples - count);
                    int got = s.Read(buf, 0, want);
                    if (got <= 0) break;
                    for (int i = 0; i < got; i++)
                    {
                        double v = buf[i];
                        sumSq += v * v;
                        blockSq += v * v;
                        blockN++;
                        if (blockN >= hop)
                        {
                            if (envCount < envCap)
                                env[envCount++] = (float)Math.Sqrt(blockSq / blockN);
                            blockSq = 0; blockN = 0;
                        }
                    }
                    count += got;
                }
                if (blockN > 0 && envCount < envCap)
                    env[envCount++] = (float)Math.Sqrt(blockSq / blockN);

                if (count > 0)
                {
                    double rms = Math.Sqrt(sumSq / count);
                    a.LoudnessDb = (float)(20.0 * Math.Log10(rms + 1e-9));
                                          
                    if (a.LoudnessDb < -40) a.LoudnessDb = -40;
                    if (a.LoudnessDb > -4) a.LoudnessDb = -4;
                }

                if (envCount > 32)
                    DetectBpm(a, env, envCount, 22050.0 / hop);
            }
            return a;
        }

        private static void DetectBpm(TrackAnalysis a, float[] env, int n, double envRate)
        {
                                                   
            var o = new float[n];
            float mean = 0;
            for (int i = 1; i < n; i++)
            {
                float d = env[i] - env[i - 1];
                o[i] = d > 0 ? d : 0;
                mean += o[i];
            }
            mean /= Math.Max(1, n - 1);
                                                          
            for (int i = 0; i < n; i++) { o[i] = Math.Max(0, o[i] - mean * 0.2f); }

                                                    
            int minLag = (int)(envRate * 60.0 / 170.0);
            int maxLag = (int)(envRate * 60.0 / 70.0);
            if (maxLag >= n - 2) maxLag = n - 3;
            if (minLag < 2) minLag = 2;
            if (maxLag <= minLag) return;

                        
            double oMean = 0; for (int i = 0; i < n; i++) oMean += o[i];
            oMean /= n;

            double bestScore = -1; int bestLag = 0;
            double norm0 = 0;
            for (int i = 0; i < n; i++) { double v = o[i] - oMean; norm0 += v * v; }
            if (norm0 < 1e-9) return;

            for (int lag = minLag; lag <= maxLag; lag++)
            {
                double num = 0, denB = 0;
                int count = n - lag;
                for (int i = 0; i < count; i++)
                {
                    double x = o[i] - oMean;
                    double y = o[i + lag] - oMean;
                    num += x * y;
                    denB += y * y;
                }
                double score = num / Math.Sqrt(norm0 * denB + 1e-9);
                                                                
                double bpm = 60.0 * envRate / lag;
                double bias = 1.0 + 0.03 * Math.Exp(-Math.Pow((bpm - 120) / 40.0, 2));
                score *= bias;
                if (score > bestScore) { bestScore = score; bestLag = lag; }
            }

            if (bestLag > 0 && bestScore > 0.05)
            {
                a.Bpm = (float)(60.0 * envRate / bestLag);
                a.BeatConfidence = (float)Math.Max(0, Math.Min(1, bestScore));

                                                                                                  
                int search = Math.Min(n - 1, bestLag * 2);
                float bestVal = -1; int bestIdx = 0;
                for (int i = 0; i < search; i++)
                {
                                                                      
                    double phaseScore = 0;
                    int k = 0;
                    for (int j = i; j < n; j += bestLag) { phaseScore += o[j]; k++; }
                    phaseScore = k > 0 ? phaseScore / k : 0;
                    if (phaseScore > bestVal) { bestVal = (float)phaseScore; bestIdx = i; }
                }
                a.FirstBeatSec = (float)(bestIdx / envRate);
            }
        }

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"loudnessDb\":").Append(LoudnessDb.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(",\"bpm\":").Append(Bpm.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(",\"firstBeatSec\":").Append(FirstBeatSec.ToString("F4", CultureInfo.InvariantCulture));
            sb.Append(",\"beatConfidence\":").Append(BeatConfidence.ToString("F3", CultureInfo.InvariantCulture));
            sb.Append("}");
            return sb.ToString();
        }

        public static TrackAnalysis FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var a = new TrackAnalysis();
            a.LoudnessDb = ReadFloat(json, "loudnessDb", a.LoudnessDb);
            a.Bpm = ReadFloat(json, "bpm", a.Bpm);
            a.FirstBeatSec = ReadFloat(json, "firstBeatSec", a.FirstBeatSec);
            a.BeatConfidence = ReadFloat(json, "beatConfidence", a.BeatConfidence);
            return a;
        }

        private static float ReadFloat(string json, string key, float def)
        {
            string needle = "\"" + key + "\":";
            int i = json.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return def;
            i += needle.Length;
            int j = i;
            while (j < json.Length && (char.IsDigit(json[j]) || json[j] == '-' || json[j] == '.' )) j++;
            float v;
            if (float.TryParse(json.Substring(i, j - i), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                return v;
            return def;
        }
    }
}
