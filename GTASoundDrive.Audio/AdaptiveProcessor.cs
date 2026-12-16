using System;
using NAudio.Wave;

namespace GTASoundDrive.Audio
{
    internal sealed class Biquad
    {
        private double b0 = 1, b1, b2, a1, a2;
        private readonly double[] z1 = new double[2];
        private readonly double[] z2 = new double[2];

        private void Set(double nb0, double nb1, double nb2, double na0, double na1, double na2)
        {
            b0 = nb0 / na0; b1 = nb1 / na0; b2 = nb2 / na0;
            a1 = na1 / na0; a2 = na2 / na0;
        }

        public void Reset() { z1[0] = z1[1] = z2[0] = z2[1] = 0; }

        public void LowShelf(double fs, double f0, double gainDb, double S)
        {
            double A = Math.Pow(10, gainDb / 40);
            double w = 2 * Math.PI * f0 / fs;
            double cw = Math.Cos(w), sw = Math.Sin(w);
            double al = sw / 2 * Math.Sqrt((A + 1 / A) * (1 / S - 1) + 2);
            double sA = 2 * Math.Sqrt(A) * al;
            Set(A * ((A + 1) - (A - 1) * cw + sA),
                2 * A * ((A - 1) - (A + 1) * cw),
                A * ((A + 1) - (A - 1) * cw - sA),
                (A + 1) + (A - 1) * cw + sA,
                -2 * ((A - 1) + (A + 1) * cw),
                (A + 1) + (A - 1) * cw - sA);
        }

        public void HighShelf(double fs, double f0, double gainDb, double S)
        {
            double A = Math.Pow(10, gainDb / 40);
            double w = 2 * Math.PI * f0 / fs;
            double cw = Math.Cos(w), sw = Math.Sin(w);
            double al = sw / 2 * Math.Sqrt((A + 1 / A) * (1 / S - 1) + 2);
            double sA = 2 * Math.Sqrt(A) * al;
            Set(A * ((A + 1) + (A - 1) * cw + sA),
                -2 * A * ((A - 1) + (A + 1) * cw),
                A * ((A + 1) + (A - 1) * cw - sA),
                (A + 1) - (A - 1) * cw + sA,
                2 * ((A - 1) - (A + 1) * cw),
                (A + 1) - (A - 1) * cw - sA);
        }

        public void Peaking(double fs, double f0, double gainDb, double Q)
        {
            double A = Math.Pow(10, gainDb / 40);
            double w = 2 * Math.PI * f0 / fs;
                double cw = Math.Cos(w), sw = Math.Sin(w);
                double al = sw / (2 * Q);
            Set(1 + al * A, -2 * cw, 1 - al * A,
                1 + al / A, -2 * cw, 1 - al / A);
        }

        public void LowPass(double fs, double f0, double Q)
        {
            double w = 2 * Math.PI * f0 / fs;
            double cw = Math.Cos(w), al = Math.Sin(w) / (2 * Q);
            Set((1 - cw) / 2, 1 - cw, (1 - cw) / 2, 1 + al, -2 * cw, 1 - al);
        }

        public void HighPass(double fs, double f0, double Q)
        {
            double w = 2 * Math.PI * f0 / fs;
            double cw = Math.Cos(w), al = Math.Sin(w) / (2 * Q);
            Set((1 + cw) / 2, -(1 + cw), (1 + cw) / 2, 1 + al, -2 * cw, 1 - al);
        }

        public void BandPass(double fs, double f0, double Q)
        {
            double w = 2 * Math.PI * f0 / fs;
            double cw = Math.Cos(w), al = Math.Sin(w) / (2 * Q);
            Set(al, 0, -al, 1 + al, -2 * cw, 1 - al);
        }

        public double Process(double x, int ch)
        {
            double y = b0 * x + z1[ch];
            z1[ch] = b1 * x - a1 * y + z2[ch];
            z2[ch] = b2 * x - a2 * y;
            if (z1[ch] > -1e-15 && z1[ch] < 1e-15) z1[ch] = 0;
            if (z2[ch] > -1e-15 && z2[ch] < 1e-15) z2[ch] = 0;
            return y;
        }
    }

    internal struct OnePole
    {
        public double y;
        public double Process(double x, double coeff) { y = x + coeff * (y - x); return y; }
    }

    internal sealed class SimpleDelay
    {
        private readonly float[] buf;
        private int pos;
        public SimpleDelay(int samples) { buf = new float[Math.Max(1, samples)]; }
        public float Process(float x)
        {
            float y = buf[pos];
            buf[pos] = x;
            pos++; if (pos >= buf.Length) pos = 0;
            return y;
        }
    }

                                 
    internal sealed class Comb
    {
        private readonly float[] buf;
        private int pos;
        private float filterStore;
        private readonly float feedback;
        private readonly float damp1, damp2;
        public Comb(int size, float feedback, float damp)
        {
            buf = new float[Math.Max(1, size)];
            this.feedback = feedback;
            damp1 = damp; damp2 = 1f - damp;
        }
        public float Process(float input)
        {
            float output = buf[pos];
            filterStore = output * damp2 + filterStore * damp1;
            buf[pos] = input + filterStore * feedback;
            pos++; if (pos >= buf.Length) pos = 0;
            return output;
        }
    }

    internal sealed class Allpass
    {
        private readonly float[] buf;
        private int pos;
        private readonly float feedback;
        public Allpass(int size, float feedback)
        {
            buf = new float[Math.Max(1, size)];
            this.feedback = feedback;
        }
        public float Process(float input)
        {
            float bufout = buf[pos];
            float output = -input + bufout;
            buf[pos] = input + bufout * feedback;
            pos++; if (pos >= buf.Length) pos = 0;
            return output;
        }
    }

    public sealed class AdaptiveProcessor : ISampleProvider, IDisposable
    {
        public const int Rate = 44100;
        private const int BlockFrames = 64;
        private const int Bands = 6;

        private readonly DspParams p;
        private readonly Func<StemBundle> next;
        private readonly object sync = new object();

        private StemBundle bundle;
        private volatile bool skip;

                    
        private readonly Biquad low = new Biquad();
        private readonly Biquad high = new Biquad();
        private readonly Biquad midPeak = new Biquad();            
        private readonly Biquad lp = new Biquad();

                                                              
        private readonly Biquad[] bandBpL = new Biquad[Bands];
        private readonly Biquad[] bandBpR = new Biquad[Bands];
        private readonly double[] bandEnv = new double[Bands];
        private readonly double[] bandGainDb = new double[Bands];
        private readonly double[] bandGainSmooth = new double[Bands];
        private readonly Biquad[] bandEqL = new Biquad[Bands];
        private readonly Biquad[] bandEqR = new Biquad[Bands];
        private static readonly double[] BandFreq = { 80, 200, 500, 1200, 3000, 8000 };
        private static readonly double[] BandQ = { 0.7, 0.9, 1.0, 1.0, 1.0, 0.8 };

                                                                                           
        private readonly Biquad[] outBpL = new Biquad[Bands];
        private readonly Biquad[] outBpR = new Biquad[Bands];
        private readonly double[] outBandEnv = new double[Bands];
        private readonly float[] outputBandRms = new float[Bands];

                                         
        private readonly Biquad compLowLpL = new Biquad();
        private readonly Biquad compLowLpR = new Biquad();
        private readonly Biquad compHighHpL = new Biquad();
        private readonly Biquad compHighHpR = new Biquad();
        private double compLowEnv, compMidEnv, compHighEnv;

                              
        private readonly Comb[] combL = { new Comb(1116, 0.78f, 0.20f), new Comb(1188, 0.78f, 0.20f), new Comb(1277, 0.78f, 0.20f) };
        private readonly Comb[] combR = { new Comb(1139, 0.78f, 0.20f), new Comb(1211, 0.78f, 0.20f), new Comb(1300, 0.78f, 0.20f) };
        private readonly Allpass apL = new Allpass(556, 0.5f);
        private readonly Allpass apR = new Allpass(579, 0.5f);

                          
        private double cfLpL, cfLpR;

                                                                              
        private double sideTiltS, passS, passApplied;
        private double engineTexS, roadTexS, windTexS, engineHzS;
        private readonly Biquad passBpL = new Biquad();
        private readonly Biquad passBpR = new Biquad();
        private readonly Biquad engineLpL = new Biquad();
        private readonly Biquad engineLpR = new Biquad();
        private readonly Biquad roadBpL = new Biquad();
        private readonly Biquad roadBpR = new Biquad();
        private readonly Biquad windHpL = new Biquad();
        private readonly Biquad windHpR = new Biquad();
        private readonly Biquad tiltHpL = new Biquad();
        private readonly Biquad tiltHpR = new Biquad();
        private readonly Biquad tiltLpL = new Biquad();
        private readonly Biquad tiltLpR = new Biquad();
        private double enginePhase;
        private uint noiseState = 0x13A9F21Bu;

        private bool init;
        private double gainDbS, lowS, highS, widthS, logCutS, fadeS;
        private double duckDbS, reverbMixS, crossfeedS;
        private double driveGainDbS, brakeDuckDbS;
        private double lowApplied = 1e9, highApplied = 1e9, cutApplied = 1e9, midApplied = 1e9;
        private readonly double[] bandEqApplied = { 1e9, 1e9, 1e9, 1e9, 1e9, 1e9 };
        private double lastGain;
        private double env;
        private volatile float currentFade;
        private double samplePos;                           

                               
        private double gDrums = 1, gBass = 1, gMusic = 1, gVocals = 1, gFull = 1;

        private const double LimThr = 0.90;
        private readonly double limAtk = Math.Exp(-1.0 / (0.001 * Rate));
        private readonly double limRel = Math.Exp(-1.0 / (0.150 * Rate));

        private readonly float[] tmpA = new float[BlockFrames * 2];
        private readonly float[] tmpB = new float[BlockFrames * 2];
        private readonly float[] tmpC = new float[BlockFrames * 2];
        private readonly float[] tmpD = new float[BlockFrames * 2];
        private readonly float[] tmpE = new float[BlockFrames * 2];

        public WaveFormat WaveFormat { get; private set; }
        public float CurrentFade { get { return currentFade; } }
        public double CurrentTimeSec { get { return samplePos / Rate; } }
                                                                                     
        public float[] OutputBandRms { get { return outputBandRms; } }

        public AdaptiveProcessor(DspParams parameters, Func<StemBundle> nextTrack)
        {
            p = parameters;
            next = nextTrack;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
            for (int i = 0; i < Bands; i++)
            {
                bandBpL[i] = new Biquad();
                bandBpR[i] = new Biquad();
                bandEqL[i] = new Biquad();
                bandEqR[i] = new Biquad();
                outBpL[i] = new Biquad();
                outBpR[i] = new Biquad();
                bandBpL[i].BandPass(Rate, BandFreq[i], BandQ[i]);
                bandBpR[i].BandPass(Rate, BandFreq[i], BandQ[i]);
                bandEqL[i].Peaking(Rate, BandFreq[i], 0, BandQ[i]);
                bandEqR[i].Peaking(Rate, BandFreq[i], 0, BandQ[i]);
                outBpL[i].BandPass(Rate, BandFreq[i], BandQ[i]);
                outBpR[i].BandPass(Rate, BandFreq[i], BandQ[i]);
            }
            compLowLpL.LowPass(Rate, 180, 0.707);
            compLowLpR.LowPass(Rate, 180, 0.707);
            compHighHpL.HighPass(Rate, 3500, 0.707);
            compHighHpR.HighPass(Rate, 3500, 0.707);
            passBpL.BandPass(Rate, 1800, 0.8);
            passBpR.BandPass(Rate, 1800, 0.8);
            passApplied = 1800;

            engineLpL.LowPass(Rate, 300, 0.707);
            engineLpR.LowPass(Rate, 300, 0.707);
            roadBpL.BandPass(Rate, 600, 0.7);
            roadBpR.BandPass(Rate, 600, 0.7);
            windHpL.HighPass(Rate, 3500, 0.707);
            windHpR.HighPass(Rate, 3500, 0.707);
            tiltHpL.HighPass(Rate, 2500, 0.707);
            tiltHpR.HighPass(Rate, 2500, 0.707);
            tiltLpL.LowPass(Rate, 2500, 0.707);
            tiltLpR.LowPass(Rate, 2500, 0.707);
        }

        private double NextNoise()
        {
            uint x = noiseState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            noiseState = x;
            return (x / (double)uint.MaxValue) * 2.0 - 1.0;
        }

        public void RequestSkip() { skip = true; }

        private void Advance()
        {
            if (bundle != null) { bundle.Dispose(); bundle = null; }
            samplePos = 0;
            for (int i = 0; i < Bands; i++) outBandEnv[i] = 0;
            try { bundle = next(); } catch { bundle = null; }
        }

        private static int ReadSource(TrackSource src, float[] buf, int off, int n)
        {
            if (src == null) return 0;
            return src.Read(buf, off, n);
        }

        private int FillBundle(float[] dst, int off, int n)
        {
                                                                                     
            Array.Clear(dst, off, n);
            int maxGot = 0;
            int empties = 0;
            while (maxGot == 0)
            {
                if (skip) { skip = false; Advance(); }
                if (bundle == null)
                {
                    Advance();
                    if (bundle == null) return 0;
                }

                                        
                int gotDrums = 0, gotBass = 0, gotMusic = 0, gotVocals = 0, gotFull = 0;
                if (bundle.Drums != null) { Array.Clear(tmpA, 0, n); gotDrums = ReadSource(bundle.Drums, tmpA, 0, n); }
                if (bundle.Bass != null) { Array.Clear(tmpB, 0, n); gotBass = ReadSource(bundle.Bass, tmpB, 0, n); }
                if (bundle.Music != null) { Array.Clear(tmpC, 0, n); gotMusic = ReadSource(bundle.Music, tmpC, 0, n); }
                if (bundle.Vocals != null) { Array.Clear(tmpD, 0, n); gotVocals = ReadSource(bundle.Vocals, tmpD, 0, n); }
                if (bundle.Full != null) { Array.Clear(tmpE, 0, n); gotFull = ReadSource(bundle.Full, tmpE, 0, n); }

                maxGot = Math.Max(gotFull, Math.Max(gotDrums, Math.Max(gotBass, Math.Max(gotMusic, gotVocals))));
                if (maxGot <= 0)
                {
                    if (++empties > 16) return 0;
                    Advance();
                    continue;
                }

                                                                                                       
                bool hasStems = bundle.HasStems;
                for (int i = 0; i < maxGot; i++)
                {
                    double s = 0;
                    if (hasStems)
                    {
                        if (i < gotDrums) s += tmpA[i] * gDrums;
                        if (i < gotBass) s += tmpB[i] * gBass;
                        if (i < gotMusic) s += tmpC[i] * gMusic;
                        if (i < gotVocals) s += tmpD[i] * gVocals;
                                                                                                    
                        if (bundle.Full != null && i < gotFull)
                        {
                            double missing = 0;
                            if (bundle.Drums == null) missing += gDrums;
                            if (bundle.Bass == null) missing += gBass;
                            if (bundle.Music == null) missing += gMusic;
                            if (bundle.Vocals == null) missing += gVocals;
                            if (missing > 0) s += tmpE[i] * (missing / 4.0);
                        }
                    }
                    else
                    {
                        if (i < gotFull) s += tmpE[i] * gFull;
                    }
                    dst[off + i] = (float)s;
                }

                                                                                                                 
                                                                    
                if (maxGot < n && maxGot > 0)
                {
                                                                                                           
                }
                break;
            }
            return maxGot;
        }

        public int Read(float[] buffer, int offset, int count)
        {
            lock (sync)
            {
                int done = 0;
                while (done < count)
                {
                    int want = Math.Min(BlockFrames * 2, count - done);
                    int got = FillBundle(buffer, offset + done, want);
                    int frames = got / 2;
                    if (frames <= 0) break;
                    ProcessBlock(buffer, offset + done, frames);
                    samplePos += frames;
                    done += frames * 2;
                }
                return done;
            }
        }

        private static double Db2Lin(double db) { return Math.Pow(10, db / 20); }
        private static double Clamp(double x, double a, double b) { return x < a ? a : (x > b ? b : x); }

        private void ProcessBlock(float[] buf, int off, int frames)
        {
            double dt = frames / (double)Rate;
            double a = 1 - Math.Exp(-dt / 0.040);                              
            double af = 1 - Math.Exp(-dt / 0.250);                  
            double ag = 1 - Math.Exp(-dt / 0.080);                                 

            double tg = p.GainDb;
            double tl = p.LowShelfDb;
            double th = p.HighShelfDb;
            double tc = Math.Log(Math.Max(100.0, p.LowpassHz));
            double tw = p.Width;
            double tf = Clamp(p.Fade, 0, 1) * Clamp(p.SystemFade, 0, 1);
            double tduck = p.DuckDb;
            double tdrive = Clamp(p.DriveGainDb, 0, 12);
            double tbrake = Clamp(p.BrakeDuckDb, -14, 0);
            double trev = Math.Max(0, Math.Min(0.35, p.ReverbMix));
            double tcf = Math.Max(0, Math.Min(0.45, p.Crossfeed));
            double ttilt = Clamp(p.SideTilt, -1, 1);
            double tpass = Clamp(p.PassPulse, 0, 1);
            double teng = Clamp(p.EngineTexture, 0, 1);
            double troad = Clamp(p.RoadTexture, 0, 1);
            double twind = Clamp(p.WindTexture, 0, 1);
            double thz = Clamp(p.EngineHz, 30, 250);

                                   
            double td = Clamp(p.DrumsGain, 0, 1.5);
            double tb = Clamp(p.BassGain, 0, 1.5);
            double tm = Clamp(p.MusicGain, 0, 1.5);
            double tv = Clamp(p.VocalsGain, 0, 1.5);
            double tfull = Clamp(p.FullGain, 0, 1.5);

            if (!init)
            {
                gainDbS = tg; lowS = tl; highS = th; logCutS = tc; widthS = tw; fadeS = tf;
                duckDbS = tduck; reverbMixS = trev; crossfeedS = tcf;
                driveGainDbS = tdrive; brakeDuckDbS = tbrake;
                sideTiltS = ttilt; passS = tpass;
                engineTexS = teng; roadTexS = troad; windTexS = twind; engineHzS = thz;
                gDrums = td; gBass = tb; gMusic = tm; gVocals = tv; gFull = tfull;
                lastGain = Db2Lin(gainDbS + duckDbS + driveGainDbS + brakeDuckDbS) * fadeS * fadeS;
                init = true;
            }
            else
            {
                gainDbS += (tg - gainDbS) * a;
                lowS += (tl - lowS) * a;
                highS += (th - highS) * a;
                logCutS += (tc - logCutS) * a;
                widthS += (tw - widthS) * a;
                fadeS += (tf - fadeS) * af;
                duckDbS += (tduck - duckDbS) * a;
                driveGainDbS += (tdrive - driveGainDbS) *
                    (1 - Math.Exp(-dt / (tdrive > driveGainDbS ? 0.10 : 0.70)));
                brakeDuckDbS += (tbrake - brakeDuckDbS) *
                    (1 - Math.Exp(-dt / (tbrake < brakeDuckDbS ? 0.07 : 0.55)));
                reverbMixS += (trev - reverbMixS) * a;
                crossfeedS += (tcf - crossfeedS) * a;
                sideTiltS += (ttilt - sideTiltS) * a;
                passS += (tpass - passS) * (1 - Math.Exp(-dt / (tpass > passS ? 0.04 : 0.22)));
                engineTexS += (teng - engineTexS) * (1 - Math.Exp(-dt / 0.08));
                roadTexS += (troad - roadTexS) * (1 - Math.Exp(-dt / 0.15));
                windTexS += (twind - windTexS) * (1 - Math.Exp(-dt / 0.25));
                engineHzS += (thz - engineHzS) * (1 - Math.Exp(-dt / 0.12));
                gDrums += (td - gDrums) * ag;
                gBass += (tb - gBass) * ag;
                gMusic += (tm - gMusic) * ag;
                gVocals += (tv - gVocals) * ag;
                gFull += (tfull - gFull) * ag;
            }

            currentFade = (float)fadeS;

                                                   
            if (Math.Abs(lowS - lowApplied) > 0.05)
            { low.LowShelf(Rate, 180, lowS, 0.9); lowApplied = lowS; }
            if (Math.Abs(highS - highApplied) > 0.05)
            { high.HighShelf(Rate, 4000, highS, 0.9); highApplied = highS; }
                                                                                          
            double midTarget = Clamp(p.MidPeakDb + (widthS - 1.0) * 2.0, -6.0, 8.0);
            if (Math.Abs(midTarget - midApplied) > 0.1)
            { midPeak.Peaking(Rate, 1200, midTarget, 0.8); midApplied = midTarget; }
            if (Math.Abs(logCutS - cutApplied) > 0.004)
            {
                double fc = Math.Min(Math.Exp(logCutS), 0.45 * Rate);
                lp.LowPass(Rate, fc, 0.707);
                cutApplied = logCutS;
            }
                                                                                      
            double passFc = 900 + 2800 * passS;
            if (Math.Abs(passFc - passApplied) > 60)
            {
                passBpL.BandPass(Rate, passFc, 0.8);
                passBpR.BandPass(Rate, passFc, 0.8);
                passApplied = passFc;
            }

                                                                                          
                                                                      
                                                                                           
                                                               
            double refDb = -18 + gainDbS;                         
            for (int b = 0; b < Bands; b++)
            {
                double e = Math.Sqrt(bandEnv[b] + 1e-12);
                double eDb = 20 * Math.Log10(e + 1e-9);
                                                                                            
                                                               
                double want = Clamp((refDb - eDb) * 0.15, -3.0, 4.0);
                                                                               
                double engineBias = 0;
                if (BandFreq[b] <= 200) engineBias = lowS * 0.25;
                else if (BandFreq[b] >= 3000) engineBias = highS * 0.25;
                want = Clamp(want + engineBias, -4.0, 6.0);
                bandGainDb[b] = want;
                bandGainSmooth[b] += (bandGainDb[b] - bandGainSmooth[b]) * (1 - Math.Exp(-dt / 0.25));
                if (Math.Abs(bandGainSmooth[b] - bandEqApplied[b]) > 0.15)
                {
                    bandEqL[b].Peaking(Rate, BandFreq[b], bandGainSmooth[b], BandQ[b]);
                    bandEqR[b].Peaking(Rate, BandFreq[b], bandGainSmooth[b], BandQ[b]);
                    bandEqApplied[b] = bandGainSmooth[b];
                }
            }

            double fadeAmp = fadeS < 0.003 ? 0 : fadeS * fadeS;
            double totalGainDb = gainDbS + duckDbS + driveGainDbS + brakeDuckDbS;
            double g1 = Db2Lin(totalGainDb) * fadeAmp;
            double g0 = lastGain;
            double step = (g1 - g0) / frames;
            lastGain = g1;

                                                                  
            double compThresh = p.CompThresholdDb;
            double compRatio = Math.Max(1.0, p.CompRatio);
            double compAtk = Math.Exp(-1.0 / (0.010 * Rate));
            double compRel = Math.Exp(-1.0 / (0.180 * Rate));

            for (int i = 0; i < frames; i++)
            {
                int idx = off + i * 2;
                double g = g0 + step * (i + 1);

                double l = buf[idx];
                double r = buf[idx + 1];

                                                    
                double loL = compLowLpL.Process(l, 0);
                double loR = compLowLpR.Process(r, 1);
                double hiL = compHighHpL.Process(l, 0);
                double hiR = compHighHpR.Process(r, 1);
                double midL = l - loL;
                double midR = r - loR;
                double loAbs = Math.Max(Math.Abs(loL), Math.Abs(loR));
                double midAbs = Math.Max(Math.Abs(midL), Math.Abs(midR));
                double hiAbs = Math.Max(Math.Abs(hiL), Math.Abs(hiR));
                compLowEnv = loAbs > compLowEnv ? compAtk * compLowEnv + (1 - compAtk) * loAbs : compRel * compLowEnv + (1 - compRel) * loAbs;
                compMidEnv = midAbs > compMidEnv ? compAtk * compMidEnv + (1 - compAtk) * midAbs : compRel * compMidEnv + (1 - compRel) * midAbs;
                compHighEnv = hiAbs > compHighEnv ? compAtk * compHighEnv + (1 - compAtk) * hiAbs : compRel * compHighEnv + (1 - compRel) * hiAbs;

                double cgLow = CompGain(compLowEnv, compThresh - 2, compRatio);
                double cgMid = CompGain(compMidEnv, compThresh, compRatio);
                double cgHigh = CompGain(compHighEnv, compThresh + 2, Math.Max(1.0, compRatio - 0.3));

                                                           
                double loLO = loL * cgLow, loRO = loR * cgLow;
                double hiLO = hiL * cgHigh, hiRO = hiR * cgHigh;
                double midLO = (l - loL) * cgMid;
                double midRO = (r - loR) * cgMid;
                                                
                l = loLO + midLO + (hiLO - hiL * cgMid) * 0.5;
                r = loRO + midRO + (hiRO - hiR * cgMid) * 0.5;

                          
                l = low.Process(l, 0);
                r = low.Process(r, 1);
                l = midPeak.Process(l, 0);
                r = midPeak.Process(r, 1);
                l = high.Process(l, 0);
                r = high.Process(r, 1);

                                      
                for (int b = 0; b < Bands; b++)
                {
                              
                    double bl = bandBpL[b].Process(l, 0);
                    double br = bandBpR[b].Process(r, 1);
                    double be = 0.5 * (bl * bl + br * br);
                    double bc = be > bandEnv[b] ? 0.995 : 0.9995;                             
                    bandEnv[b] = bc * bandEnv[b] + (1 - bc) * be;
                            
                    l = bandEqL[b].Process(l, 0);
                    r = bandEqR[b].Process(r, 1);
                }

                                           
                l = lp.Process(l, 0);
                r = lp.Process(r, 1);

                                                                                         
                                                                                 
                if (engineTexS > 0.001)
                {
                    enginePhase += 2.0 * Math.PI * engineHzS / Rate;
                    if (enginePhase > 2.0 * Math.PI) enginePhase -= 2.0 * Math.PI;
                    double tone = Math.Sin(enginePhase) + 0.40 * Math.Sin(2 * enginePhase) +
                                  0.15 * Math.Sin(3 * enginePhase);
                    double rumbleL = engineLpL.Process(NextNoise(), 0);
                    double rumbleR = engineLpR.Process(NextNoise(), 1);
                    double amt = engineTexS * 0.030;
                    l += (tone * 0.75 + rumbleL) * amt;
                    r += (tone * 0.75 + rumbleR) * amt;
                }
                if (roadTexS > 0.001)
                {
                    double roadL = roadBpL.Process(NextNoise(), 0);
                    double roadR = roadBpR.Process(NextNoise(), 1);
                    double amt = roadTexS * 0.018;
                    l += roadL * amt;
                    r += roadR * amt;
                }
                if (windTexS > 0.001)
                {
                    double windL = windHpL.Process(NextNoise(), 0);
                    double windR = windHpR.Process(NextNoise(), 1);
                    double amt = windTexS * 0.016;
                    l += windL * amt;
                    r += windR * amt;
                }

                                                                                         
                                                                                         
                if (passS > 0.001)
                {
                    double nL = NextNoise();
                    double nR = NextNoise();
                    double whooshL = passBpL.Process(nL, 0);
                    double whooshR = passBpR.Process(nR, 1);
                    double amt = passS * passS * 0.045;
                    l += whooshL * amt;
                    r += whooshR * amt;
                }

                l *= g; r *= g;

                                                                                                
                double mMid = (l + r) * 0.5;
                double mSide = (l - r) * 0.5 * widthS;
                double tilt = sideTiltS * 0.12;
                l = mMid + mSide * (1 + tilt);
                r = mMid - mSide * (1 - tilt);

                                                                   
                if (crossfeedS > 0.001)
                {
                    double cf = crossfeedS;
                    double cut = 0.15;                                         
                    cfLpL += cut * (l - cfLpL);
                    cfLpR += cut * (r - cfLpR);
                    double ll = l * (1 - cf * 0.5) + cfLpR * cf;
                    double rr = r * (1 - cf * 0.5) + cfLpL * cf;
                    l = ll; r = rr;
                }

                                       
                if (reverbMixS > 0.001)
                {
                    float inL = (float)l;
                    float inR = (float)r;
                    float wetL = 0, wetR = 0;
                    for (int c = 0; c < combL.Length; c++) wetL += combL[c].Process(inL);
                    for (int c = 0; c < combR.Length; c++) wetR += combR[c].Process(inR);
                    wetL = apL.Process(wetL / combL.Length);
                    wetR = apR.Process(wetR / combR.Length);
                    double mix = reverbMixS;
                    l = l * (1 - mix) + wetL * mix;
                    r = r * (1 - mix) + wetR * mix;
                }

                                                                                     
                                                                                    
                                                                                 
                double ear = sideTiltS;
                double earGainL = 1 + 0.30 * ear;
                double earGainR = 1 - 0.30 * ear;
                double toneMix = 0.30 * Math.Abs(ear);
                double hpL = tiltHpL.Process(l, 0);
                double hpR = tiltHpR.Process(r, 1);
                double lpL = tiltLpL.Process(l, 0);
                double lpR = tiltLpR.Process(r, 1);
                if (ear >= 0)
                {
                    l = (l * (1 - toneMix) + hpL * toneMix) * earGainL;
                    r = (r * (1 - toneMix) + lpR * toneMix) * earGainR;
                }
                else
                {
                    l = (l * (1 - toneMix) + lpL * toneMix) * earGainL;
                    r = (r * (1 - toneMix) + hpR * toneMix) * earGainR;
                }

                               
                double peak = Math.Max(Math.Abs(l), Math.Abs(r));
                env = peak > env ? limAtk * env + (1 - limAtk) * peak
                                 : limRel * env + (1 - limRel) * peak;
                double lim = env > LimThr ? LimThr / env : 1.0;
                l *= lim; r *= lim;

                double outL = SoftClip(l);
                double outR = SoftClip(r);

                                                                                  
                                                                  
                for (int b = 0; b < Bands; b++)
                {
                    double bl = outBpL[b].Process(outL, 0);
                    double br = outBpR[b].Process(outR, 1);
                    double e = 0.5 * (bl * bl + br * br);
                    double c = e > outBandEnv[b] ? 0.995 : 0.9995;
                    outBandEnv[b] = c * outBandEnv[b] + (1 - c) * e;
                }

                buf[idx] = (float)outL;
                buf[idx + 1] = (float)outR;
            }

            for (int b = 0; b < Bands; b++)
                outputBandRms[b] = (float)Math.Sqrt(outBandEnv[b]);
        }

        private static double CompGain(double env, double threshDb, double ratio)
        {
            if (env <= 1e-9) return 1.0;
            double envDb = 20 * Math.Log10(env);
            if (envDb <= threshDb) return 1.0;
            double over = envDb - threshDb;
            double outDb = threshDb + over / ratio;
            return Db2Lin(outDb - envDb);
        }

        private static double SoftClip(double x)
        {
            double ax = Math.Abs(x);
            if (ax <= 0.95) return x;
            double y = 0.95 + 0.05 * Math.Tanh((ax - 0.95) / 0.05);
            return x < 0 ? -y : y;
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (bundle != null) { bundle.Dispose(); bundle = null; }
            }
        }
    }
}
