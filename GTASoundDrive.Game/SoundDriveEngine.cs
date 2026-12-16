using System;
using GTASoundDrive.Audio;

namespace GTASoundDrive
{
    public struct Telemetry
    {
        public double Dt;
        public double SpeedMs;
        public double Rpm;                    
        public double Throttle;               
        public double Brake;                  
        public double AccelLongG;                         
        public double AccelLatG;                          
        public double ImpactG;                                        
        public double SteerRateDegS;
        public double SlipAngleDeg;
        public bool InAir;
        public bool Rain;
        public double BodyHealth;                

                   
        public int Gear;
        public int HighGear;
        public bool GearShifted;
        public double RpmDrop;                                                          
        public double WheelSlipMax;                                        
        public double WheelSpinMax;                          
        public double SuspensionTravel;                                         
        public bool Burnout;
        public bool Handbrake;
        public double Turbo;                  
        public double Boost;                  
        public bool InTunnel;
        public bool InInterior;
        public bool IsConvertibleOpen;
        public int BrokenWindows;
        public int WantedLevel;
        public bool SirenActive;
        public bool InChase;                                 
        public bool FirstPerson;
        public bool Underwater;
        public bool CutsceneOrMissionBlocked;
        public double NearbyTrafficSpeed;                                  
        public double SurfaceRoughness;                                       
        public double SurfaceGrip;                                     
        public bool OnWaterSurface;

                          
        public double YawRateDegS;                                    
        public double SteerAbsDeg;                                      
        public double SteerSignedDeg;                                                 
        public double PassPulse;                                            
        public double DriftFactor;                                      
        public double SharpTurn;                             

                                                                           
        public bool GameMeasured;
        public double GameNoiseLowDb;
        public double GameNoiseMidDb;
        public double GameNoiseHighDb;
        public double OwnOutputLowDb;
        public double OwnOutputMidDb;
        public double OwnOutputHighDb;

                          
        public double WindOffsetDb;
        public double EngineOffsetDb;
        public double CabinNoiseOffsetDb;                             
        public double VehicleIntensityScale;
    }

    public sealed class SoundDriveEngine
    {
                                                     
        public double BaseVolume = 0.60;                                              
               
        public double ListeningDb = 62.0;
        public double SnrTargetDb = 1.0;                                           
        public double CompSlope = 0.55;
        public double MaxBoostDb = 10.0;
        public double HysteresisDb = 0.4;
                                                                                          
        public double GameNoiseCalibrationDb = 80.0;
        public double GameNoiseBlend = 0.65;
        public double GameHeadroomDb = 4.0;                                                
        public double GameDuckMaxDb = 12.0;
        public double GameDuckAttackSec = 0.15;
        public double GameDuckReleaseSec = 1.5;
        public double BoostAttackSec = 2.0;
        public double BoostReleaseSec = 4.5;
                      
        public double IntensityRiseSec = 0.4;
        public double IntensityFallSec = 2.0;
        public double CalmTrimDb = 2.5;
        public double SpeedDriveDb = 4.5;                                                  
        public double SensitivityDb = 3.0;                                                                        
        public double AccelResponseDb = 8.0;                                                         
        public double AccelAttackSec = 0.12;
        public double AccelReleaseSec = 1.2;
        public double DriveMaxDb = 10.0;
        public double DriveAttackSec = 0.08;
        public double DriveReleaseSec = 0.55;
        public double BrakeDuckMaxDb = 10.0;
        public double BrakeDuckAttackSec = 0.07;
        public double BrakeDuckReleaseSec = 0.65;
        public double GainRiseDbPerSec = 10.0;
        public double GainFallDbPerSec = 3.0;
        public double CutoffClosedHz = 2200.0;
        public double CutoffOpenHz = 12000.0;                                         
                                                     

                         
        public double Intensity, NoiseLow, NoiseMid, NoiseHigh, BoostMid;
        public double MusicLoudnessDb, TargetLoudnessDb;
        public double TargetGainDb, SensitivityDbApplied, BrakeDuckDbApplied, AccelBoostDbApplied;
        public double DriveGainDbApplied, TargetDriveGainDb, TargetBrakeDuckDb;
        public double IsoLowDb, IsoMidDb, IsoHighDb;
        public double MeasuredLowDb, MeasuredMidDb, MeasuredHighDb;
        public double GameDuckLowDb, GameDuckMidDb, GameDuckHighDb;

        private double rpmS, thrS;
        private double gameDuckLowS, gameDuckMidS, gameDuckHighS;
        private double brakeDuckS, accelBoostS, driveGainS;
        private int lastBeatIndex = -1;
        private double beatPulse, lastMusicTime;
        private double gainDbState = 20 * Math.Log10(0.60);
        private bool haveGain;
        private double heldMid, heldLow, heldHigh;
        private double curMid, curLow, curHigh;
        private double inten;
        private double impact, landing, brake, airFactor, airTime;
        private double shiftPulse, burnoutPulse, trafficPulse, chasePulse;
        private bool wasAir, haveBody;
        private double prevBody;

                                     
        private double drumsT, bassT, musicT, vocalsT;
        private double drumsCur, bassCur, musicCur, vocalsCur;
        private double nextQuantizeTime;
        private int quantizeBars = 4;                                            

        private static double Clamp01(double x) { return x < 0 ? 0 : (x > 1 ? 1 : x); }
        private static double Clamp(double x, double a, double b) { return x < a ? a : (x > b ? b : x); }
        private static double Smooth(double x, double a, double b)
        {
            double t = Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
        private static double DbSum(double a, double b)
        {
            return 10 * Math.Log10(Math.Pow(10, a / 10) + Math.Pow(10, b / 10));
        }
        private static double DbMix(double modelDb, double measuredDb, double measuredWeight)
        {
            double a = Math.Pow(10, modelDb / 10) * (1 - measuredWeight);
            double b = Math.Pow(10, measuredDb / 10) * measuredWeight;
            return 10 * Math.Log10(Math.Max(1e-12, a + b));
        }
        private static double Slew(double cur, double target, double dt, double up, double down)
        {
            double tau = target > cur ? up : down;
            return cur + (target - cur) * (1 - Math.Exp(-dt / tau));
        }
        private static double Hold(double held, double target, double band)
        {
            return Math.Abs(target - held) > band ? target : held;
        }
        private double Boost(double noise, double music)
        {
            return Clamp(CompSlope * Math.Max(0, noise + SnrTargetDb - music), 0, MaxBoostDb);
        }
        private double GameDuck(double ownDb, double gameDb)
        {
            if (ownDb <= -119 || gameDb <= -119) return 0;
            return Clamp(ownDb - (gameDb - GameHeadroomDb), 0, GameDuckMaxDb);
        }

        public void Reset()
        {
            inten = 0; impact = landing = brake = airFactor = airTime = 0;
            shiftPulse = burnoutPulse = trafficPulse = chasePulse = 0;
            gameDuckLowS = gameDuckMidS = gameDuckHighS = 0;
            brakeDuckS = 0; BrakeDuckDbApplied = 0;
            accelBoostS = 0; AccelBoostDbApplied = 0;
            driveGainS = 0; DriveGainDbApplied = 0;
            TargetDriveGainDb = 0; TargetBrakeDuckDb = 0;
            GameDuckLowDb = GameDuckMidDb = GameDuckHighDb = 0;
            lastBeatIndex = -1; beatPulse = 0; lastMusicTime = 0;
            haveBody = false; wasAir = false;
            drumsT = bassT = musicT = vocalsT = 0;
            drumsCur = bassCur = musicCur = vocalsCur = 0;
            nextQuantizeTime = 0;
        }

        public void Update(Telemetry t, DspParams p, TrackAnalysis analysis, double musicTimeSec, bool bypass)
        {
            double dt = Math.Max(0.001, t.Dt);

            if (bypass)
            {
                double bypassGain = 20 * Math.Log10(BaseVolume);
                p.GainDb = (float)bypassGain;
                gainDbState = bypassGain;
                haveGain = true;
                TargetGainDb = bypassGain;
                SensitivityDbApplied = 0;
                p.LowShelfDb = 0; p.MidPeakDb = 0; p.HighShelfDb = 0;
                p.LowpassHz = 20000; p.Width = 1;
                p.SideTilt = 0; p.PassPulse = 0;
                p.EngineTexture = 0; p.RoadTexture = 0; p.WindTexture = 0; p.EngineHz = 60;
                p.DrumsGain = 1; p.BassGain = 1; p.MusicGain = 1; p.VocalsGain = 1; p.FullGain = 1;
                p.ReverbMix = 0; p.Crossfeed = 0; p.DuckDb = 0;
                p.DriveGainDb = 0; p.BrakeDuckDb = 0;
                p.CompRatio = 1.0f; p.CompThresholdDb = -6f;
                IsoLowDb = IsoMidDb = IsoHighDb = 0;
                MeasuredLowDb = MeasuredMidDb = MeasuredHighDb = -120;
                GameDuckLowDb = GameDuckMidDb = GameDuckHighDb = 0;
                gameDuckLowS = gameDuckMidS = gameDuckHighS = 0;
                brakeDuckS = 0; BrakeDuckDbApplied = 0;
                accelBoostS = 0; AccelBoostDbApplied = 0;
                driveGainS = 0; DriveGainDbApplied = 0;
                TargetDriveGainDb = 0; TargetBrakeDuckDb = 0;
                lastBeatIndex = -1; beatPulse = 0; lastMusicTime = 0;
                return;
            }

                                                                          
            rpmS += (t.Rpm - rpmS) * (1 - Math.Exp(-dt / 0.4));
            thrS += (t.Throttle - thrS) * (1 - Math.Exp(-dt / 0.5));

            double v = Math.Max(t.SpeedMs * 3.6, 10.0) / 10.0;
            double road = 38 + 28 * Math.Log10(v) + t.CabinNoiseOffsetDb;
            double rough = t.SurfaceRoughness;
            double grip = Clamp(t.SurfaceGrip, 0, 1);
            road += 6 * rough - 4 * (1 - grip);                                  
            double wind = 8 + 50 * Math.Log10(v) + t.WindOffsetDb + t.CabinNoiseOffsetDb * 0.3;
            double eng = 38 + 20 * rpmS + 5 * thrS + t.EngineOffsetDb + t.CabinNoiseOffsetDb * 0.5;
            if (t.Turbo > 0.05) eng = DbSum(eng, 34 + 12 * t.Turbo);                       

            double nLow = DbSum(eng, road - 3);
            double nMid = DbSum(DbSum(road, wind - 8), eng - 6);
            double nHigh = DbSum(wind, road - 14);
            if (t.Rain) { nMid = DbSum(nMid, 52); nHigh = DbSum(nHigh, 54); }
            if (t.OnWaterSurface) { nLow = DbSum(nLow, 46); nMid = DbSum(nMid, 42); }
            if (t.InTunnel) { nMid = DbSum(nMid, nMid - 3); nLow = DbSum(nLow, nLow - 2); }                                     
            if (t.InInterior) { nLow = DbSum(nLow, 40); nMid = DbSum(nMid, 38); }
            if (t.SirenActive) { nMid = DbSum(nMid, 60); nHigh = DbSum(nHigh, 58); }
            if (t.Burnout) { nMid = DbSum(nMid, 58); nHigh = DbSum(nHigh, 56); }
            if (t.Handbrake && t.SpeedMs > 5) { nMid = DbSum(nMid, 52); nHigh = DbSum(nHigh, 50); }
            if (t.BrokenWindows > 0)
            {
                nMid = DbSum(nMid, 46 + Math.Min(9, t.BrokenWindows * 3));
                nHigh = DbSum(nHigh, 48 + Math.Min(9, t.BrokenWindows * 2));
            }
            if (t.IsConvertibleOpen) { nMid = DbSum(nMid, 50); nHigh = DbSum(nHigh, 56); }

                                                                                       
                                                                                           
            MeasuredLowDb = t.GameNoiseLowDb;
            MeasuredMidDb = t.GameNoiseMidDb;
            MeasuredHighDb = t.GameNoiseHighDb;
            if (t.GameMeasured)
            {
                                                                                         
                                                                               
                if (t.GameNoiseLowDb > -85)
                    nLow = DbMix(nLow, t.GameNoiseLowDb + GameNoiseCalibrationDb, GameNoiseBlend);
                if (t.GameNoiseMidDb > -85)
                    nMid = DbMix(nMid, t.GameNoiseMidDb + GameNoiseCalibrationDb, GameNoiseBlend);
                if (t.GameNoiseHighDb > -85)
                    nHigh = DbMix(nHigh, t.GameNoiseHighDb + GameNoiseCalibrationDb, GameNoiseBlend);
            }

                                                                                        
                                                                                        
                                                 
            double gameLowFs = t.GameMeasured && t.GameNoiseLowDb > -85
                ? t.GameNoiseLowDb
                : nLow - GameNoiseCalibrationDb;
            double gameMidFs = t.GameMeasured && t.GameNoiseMidDb > -85
                ? t.GameNoiseMidDb
                : nMid - GameNoiseCalibrationDb;
            double gameHighFs = t.GameMeasured && t.GameNoiseHighDb > -85
                ? t.GameNoiseHighDb
                : nHigh - GameNoiseCalibrationDb;

                                                                                 
                                                                                     
            double duckWeight = t.GameMeasured ? 1.0 : 0.55;
            double duckLowTarget = duckWeight * GameDuck(t.OwnOutputLowDb, gameLowFs);
            double duckMidTarget = duckWeight * GameDuck(t.OwnOutputMidDb, gameMidFs);
            double duckHighTarget = duckWeight * GameDuck(t.OwnOutputHighDb, gameHighFs);
            gameDuckLowS = Slew(gameDuckLowS, duckLowTarget, dt, GameDuckAttackSec, GameDuckReleaseSec);
            gameDuckMidS = Slew(gameDuckMidS, duckMidTarget, dt, GameDuckAttackSec, GameDuckReleaseSec);
            gameDuckHighS = Slew(gameDuckHighS, duckHighTarget, dt, GameDuckAttackSec, GameDuckReleaseSec);
            GameDuckLowDb = gameDuckLowS; GameDuckMidDb = gameDuckMidS; GameDuckHighDb = gameDuckHighS;

                                                                         
                                                                                    
            double trackLoud = (analysis != null ? analysis.LoudnessDb : -14);
            double loudNorm = Clamp(-14 - trackLoud, -6, 8);                                
            double musicRef = ListeningDb + loudNorm;
            MusicLoudnessDb = trackLoud;
            TargetLoudnessDb = musicRef;

            double gLow = Boost(nLow, musicRef + 2);
            double gMid = Boost(nMid, musicRef);
            double gHigh = Boost(nHigh, musicRef - 8);

            double tMid = gMid;
            double tLow = Clamp(gLow - gMid, -2, 8);
            double tHigh = Clamp(gHigh - gMid, -4, 6);

            heldMid = Hold(heldMid, tMid, HysteresisDb);
            heldLow = Hold(heldLow, tLow, HysteresisDb);
            heldHigh = Hold(heldHigh, tHigh, HysteresisDb);

            curMid = Slew(curMid, heldMid, dt, BoostAttackSec, BoostReleaseSec);
            curLow = Slew(curLow, heldLow, dt, BoostAttackSec, BoostReleaseSec);
            curHigh = Slew(curHigh, heldHigh, dt, BoostAttackSec, BoostReleaseSec);

                                                             
            double gate = Clamp01(t.SpeedMs / 5.0);
            double speedN = 1 - Math.Exp(-t.SpeedMs / 28.0);
            double raw =
                0.16 * t.Throttle * gate +
                0.20 * speedN +
                0.10 * Clamp01(Math.Abs(t.AccelLongG) / 0.5) +
                0.10 * Clamp01(Math.Abs(t.AccelLatG) / 0.7) +
                0.08 * Clamp01(Math.Max(t.SlipAngleDeg, t.WheelSlipMax * 35.0) / 30.0) * (1.3 - 0.5 * grip) +
                0.07 * Clamp01(t.SteerRateDegS / 150.0) +
                0.06 * Clamp01(Math.Abs(t.YawRateDegS) / 55.0) * gate +
                0.06 * Clamp01(t.SharpTurn) +
                0.06 * Clamp01(t.DriftFactor) +
                0.05 * Clamp01(t.WheelSpinMax) +
                0.04 * (t.Handbrake && t.SpeedMs > 5 ? 1.0 : 0.0) * gate +
                0.04 * Clamp01(t.Turbo + t.Boost) +
                0.04 * Clamp01(t.SuspensionTravel * 2.0) +
                0.04 * Clamp01(t.PassPulse);
            raw = Clamp01(raw * 1.30 * t.VehicleIntensityScale);
            inten = Slew(inten, raw, dt, IntensityRiseSec, IntensityFallSec);

                                                                            
            if (analysis != null && analysis.Bpm > 40 && analysis.BeatIntervalSec > 0.01)
            {
                if (musicTimeSec < lastMusicTime - 0.5) { lastBeatIndex = -1; beatPulse = 0; }
                lastMusicTime = musicTimeSec;
                int beat = (int)Math.Floor((musicTimeSec - analysis.FirstBeatSec) / analysis.BeatIntervalSec);
                if (beat >= 0 && beat != lastBeatIndex)
                {
                    if (lastBeatIndex >= 0) beatPulse = 1.0;
                    lastBeatIndex = beat;
                }
            }
            beatPulse *= Math.Exp(-dt / 0.12);

                                              
            if (!haveBody) { prevBody = t.BodyHealth; haveBody = true; }
            double healthDrop = prevBody - t.BodyHealth;
            prevBody = t.BodyHealth;

            if (healthDrop > 10 || t.ImpactG > 2.5)
            {
                double lvl = Math.Max(Clamp01(healthDrop / 150.0),
                                      Clamp01((t.ImpactG - 1.5) / 3.0));
                impact = Math.Max(impact, Math.Max(0.35, lvl));
            }

            if (t.InAir) airTime += dt;
            else
            {
                if (wasAir && airTime > 0.6)
                    landing = Math.Max(landing, Clamp(airTime / 2.0, 0.3, 0.8));
                airTime = 0;
            }
            wasAir = t.InAir;
            airFactor += ((t.InAir && airTime > 0.25 ? 1.0 : 0.0) - airFactor) *
                         (1 - Math.Exp(-dt / (t.InAir ? 0.25 : 0.6)));

            if (t.Brake > 0.9 && t.SpeedMs > 18 && t.AccelLongG < -0.5)
                brake = Math.Max(brake, 0.4);
            if (t.Handbrake && t.SpeedMs > 8)
                brake = Math.Max(brake, 0.30);

                                           
            if (t.GearShifted || t.RpmDrop > 0.12)
                shiftPulse = Math.Max(shiftPulse, Clamp(0.25 + t.RpmDrop * 1.5, 0.2, 0.7));

                             
            if (t.Burnout) burnoutPulse = Math.Max(burnoutPulse, 0.5);

                                                                                       
            double relTraffic = Math.Abs(t.NearbyTrafficSpeed - t.SpeedMs);
            double pass = Math.Max(t.PassPulse, Clamp(relTraffic / 45.0, 0.0, 0.45));
            if (t.NearbyTrafficSpeed > 5 && pass > 0.05)
                trafficPulse = Math.Max(trafficPulse, Clamp(pass, 0.1, 0.85));

                                          
            double chaseTarget = 0;
            if (t.WantedLevel > 0) chaseTarget = Clamp(t.WantedLevel / 5.0, 0.2, 1.0);
            if (t.SirenActive) chaseTarget = Math.Max(chaseTarget, 0.6);
            chasePulse += (chaseTarget - chasePulse) * (1 - Math.Exp(-dt / 2.0));

            impact *= Math.Exp(-dt / 1.2);
            landing *= Math.Exp(-dt / 0.7);
            brake *= Math.Exp(-dt / 0.5);
            shiftPulse *= Math.Exp(-dt / 0.35);
            burnoutPulse *= Math.Exp(-dt / 0.8);
            trafficPulse *= Math.Exp(-dt / 0.6);

                                                                                  
                                                                               
            double brakeInput = Clamp01(t.Brake);
            double decel = Clamp01(-t.AccelLongG / 0.8);
            double brakeAmount = Clamp01(0.70 * brakeInput + 0.50 * decel) * Clamp01(t.SpeedMs / 3.0);
            double brakeDuckTarget = BrakeDuckMaxDb * brakeAmount;
            brakeDuckS = Slew(brakeDuckS, brakeDuckTarget, dt, BrakeDuckAttackSec, BrakeDuckReleaseSec);
            BrakeDuckDbApplied = brakeDuckS;
            TargetBrakeDuckDb = brakeDuckTarget;

                                                                                         
                                                                                        
            double accelRaw = Math.Max(Clamp01(Math.Max(0, t.AccelLongG) / 0.45),
                                       0.55 * Clamp01(t.Throttle)) * gate;
            accelBoostS = Slew(accelBoostS, AccelResponseDb * accelRaw, dt,
                               AccelAttackSec, AccelReleaseSec);
            AccelBoostDbApplied = accelBoostS;

            double speedLift = SpeedDriveDb * Clamp01(t.SpeedMs / 45.0) * gate;
            double driveTarget = Clamp(speedLift + accelBoostS, 0, DriveMaxDb);
            driveGainS = Slew(driveGainS, driveTarget, dt, DriveAttackSec, DriveReleaseSec);
            DriveGainDbApplied = driveGainS;
            TargetDriveGainDb = driveTarget;

            double muffle = Math.Max(Math.Max(impact, landing * 0.6),
                                     Math.Max(airFactor * 0.5, brake * 0.35));
                                                                               
            muffle = Math.Max(muffle, trafficPulse * 0.35);
            double duckDb = -7 * impact - 3 * landing - 2 * airFactor - 1.5 * shiftPulse
                            - 2.0 * trafficPulse;

                                                                               
                                                                    
                                                                
            double open = Smooth(inten, 0.0, 0.55);
            double drive = Clamp01((inten - 0.15) / 0.6);

            double drumsTarget = Clamp01(Smooth(inten, 0.05, 0.45) + 0.15 * gate);
            double bassTarget = Clamp01(Smooth(inten, 0.0, 0.25) + 0.1);
            double musicTarget = Clamp01(0.35 + 0.65 * Smooth(inten, 0.10, 0.70));
            double vocalsTarget = Clamp01(Smooth(inten, 0.35, 0.85));

                                     
            if (t.InAir && airTime > 0.25) { drumsTarget *= 0.2; bassTarget *= 0.5; vocalsTarget *= 0.3; }
            if (impact > 0.05) { vocalsTarget *= 0.2; musicTarget *= 0.6; }
            if (brake > 0.1) { drumsTarget *= 0.5; vocalsTarget *= 0.4; }
            if (t.Burnout) { drumsTarget = Math.Max(drumsTarget, 0.9); bassTarget = Math.Max(bassTarget, 0.8); }
            if (t.DriftFactor > 0.25)
            {
                drumsTarget = Math.Max(drumsTarget, 0.55 + 0.45 * t.DriftFactor);
                bassTarget = Math.Max(bassTarget, 0.60 + 0.35 * t.DriftFactor);
                vocalsTarget *= 0.75;
            }
            if (t.SharpTurn > 0.35)
            {
                drumsTarget = Math.Max(drumsTarget, 0.45 + 0.35 * t.SharpTurn);
                musicTarget = Math.Max(musicTarget, 0.45 + 0.35 * t.SharpTurn);
            }
            if (trafficPulse > 0.2)
            {
                vocalsTarget *= 0.85;
                drumsTarget = Math.Max(drumsTarget, 0.35 + 0.25 * trafficPulse);
            }

                                                                                                   
            if (beatPulse > 0.01)
            {
                double lift = beatPulse * (0.03 + 0.07 * drive);
                drumsTarget = Clamp01(drumsTarget + lift);
                bassTarget = Clamp01(bassTarget + 0.45 * lift);
                musicTarget = Clamp01(musicTarget + 0.60 * lift);
            }

                                     
            if (chasePulse > 0.05)
            {
                drumsTarget = Math.Max(drumsTarget, 0.5 + 0.5 * chasePulse);
                bassTarget = Math.Max(bassTarget, 0.6 + 0.4 * chasePulse);
                musicTarget = Math.Max(musicTarget, 0.5 + 0.5 * chasePulse);
                vocalsTarget = Math.Max(vocalsTarget, 0.3 + 0.5 * chasePulse);
            }

                                                 
            if (shiftPulse > 0.05) drumsTarget = Math.Max(drumsTarget, 0.7 + 0.3 * shiftPulse);

                                                                
            if (inten < 0.15)
            {
                drumsTarget = Math.Min(drumsTarget, 0.15 + inten);
                vocalsTarget = Math.Min(vocalsTarget, 0.1 + inten);
            }

                                                             
                                                                                                    
            bool canQuantize = analysis != null && analysis.Bpm > 40 && analysis.BeatConfidence > 0.05;
            double quantStep = canQuantize ? analysis.BeatIntervalSec * Math.Max(1, quantizeBars) : 0.25;
            bool boundary = false;
            if (musicTimeSec >= nextQuantizeTime)
            {
                boundary = true;
                                           
                if (canQuantize)
                {
                    nextQuantizeTime = analysis.NextBeat(musicTimeSec, Math.Max(1, quantizeBars));
                }
                else
                {
                    nextQuantizeTime = musicTimeSec + quantStep;
                }
            }
                                                                                                 
            drumsT = QuantizedTarget(drumsCur, drumsT, drumsTarget, boundary);
            bassT = QuantizedTarget(bassCur, bassT, bassTarget, boundary);
            musicT = QuantizedTarget(musicCur, musicT, musicTarget, boundary);
            vocalsT = QuantizedTarget(vocalsCur, vocalsT, vocalsTarget, boundary);

                                                                                                     
            double gUp = 0.12, gDown = 0.35;
            drumsCur = Slew(drumsCur, drumsT, dt, gUp, gDown);
            bassCur = Slew(bassCur, bassT, dt, gUp, gDown);
            musicCur = Slew(musicCur, musicT, dt, 0.18, 0.45);
            vocalsCur = Slew(vocalsCur, vocalsT, dt, 0.10, 0.30);

                                                                           
            double isoLow, isoMid, isoHigh;
            Iso226.GetLowMidHigh(ListeningDb, out isoLow, out isoMid, out isoHigh);
            IsoLowDb = isoLow; IsoMidDb = isoMid; IsoHighDb = isoHigh;

                                              
            double cutoff = CutoffClosedHz * Math.Pow(CutoffOpenHz / CutoffClosedHz, open);
            cutoff *= Math.Pow(0.06, muffle);
                                                                                         
            double gameMask = Clamp01((Math.Max(gameMidFs, gameHighFs) + 45.0) / 30.0);
            cutoff *= Math.Pow(0.55, gameMask);
            cutoff *= 1.0 - 0.20 * t.SharpTurn;
            cutoff *= 1.0 + 0.10 * beatPulse * inten;
            cutoff = Clamp(cutoff, 500, 20000);

            double calmTrim = -CalmTrimDb * (1 - open);

                                                                                    
                                                        
            double detail =
                0.30 * Clamp01(t.Throttle) +
                0.50 * Clamp01(Math.Max(0, t.AccelLongG) / 0.5) +
                0.20 * Clamp01(t.SpeedMs / 50.0) +
                0.35 * Clamp01(t.RpmDrop * 2.5) +
                0.25 * Clamp01(t.SteerRateDegS / 120.0) +
                0.25 * Clamp01(Math.Abs(t.YawRateDegS) / 70.0) +
                0.35 * Clamp01(t.WheelSlipMax * 3.0) +
                0.25 * Clamp01(t.DriftFactor) +
                0.25 * Clamp01(t.SharpTurn) +
                0.20 * Clamp01(t.SuspensionTravel * 2.0) +
                0.25 * (t.GearShifted ? 1.0 : 0.0) +
                0.20 * (t.Handbrake ? 1.0 : 0.0) +
                0.18 * Clamp01(t.Brake) +
                0.30 * Clamp01(t.PassPulse);
            double detailDb = SensitivityDb * Clamp01(detail) * gate;

            double targetGain =
                20 * Math.Log10(BaseVolume) +
                0.65 * curMid +
                detailDb + calmTrim + duckDb + loudNorm;
            targetGain = Clamp(targetGain, -18.0, 3.0);

                                                                                          
            if (!haveGain)
            {
                gainDbState = targetGain;
                haveGain = true;
            }
            else
            {
                double maxStep = (targetGain > gainDbState ? GainRiseDbPerSec : GainFallDbPerSec) * dt;
                double delta = targetGain - gainDbState;
                gainDbState += Clamp(delta, -maxStep, maxStep);
            }

            p.GainDb = (float)gainDbState;
            TargetGainDb = targetGain;
            SensitivityDbApplied = detailDb;
                                                                                            
            double bandDuckLow = 0.90 * gameDuckLowS;
            double bandDuckMid = 1.00 * gameDuckMidS;
            double bandDuckHigh = 1.00 * gameDuckHighS;
            p.LowShelfDb = (float)Clamp(curLow + 2.0 * inten + isoLow - bandDuckLow, -12, 14);
            p.MidPeakDb = (float)Clamp(isoMid + 0.6 * inten - bandDuckMid, -10, 8);
            p.HighShelfDb = (float)Clamp(curHigh + 2.5 * open + isoHigh - bandDuckHigh, -12, 14);
            p.LowpassHz = (float)cutoff;
            p.Width = (float)Clamp(0.75 + 0.5 * inten + 0.20 * trafficPulse, 0.6, 1.6);

                                                                             
            double turnSignal = Math.Abs(t.YawRateDegS) > 1.0 ? t.YawRateDegS
                                : (Math.Abs(t.SteerSignedDeg) > 1.0 ? t.SteerSignedDeg : t.AccelLatG);
            double turnAmount = Clamp01(Math.Max(Math.Abs(t.YawRateDegS) / 55.0,
                                                 Math.Max(Math.Abs(t.SteerSignedDeg) / 35.0,
                                                          Math.Abs(t.AccelLatG) / 0.75)) * gate);
            p.SideTilt = (float)Clamp(turnSignal >= 0 ? turnAmount : -turnAmount, -1, 1);
            p.PassPulse = (float)Clamp01(trafficPulse);

            p.DrumsGain = (float)drumsCur;
            p.BassGain = (float)bassCur;
            p.MusicGain = (float)musicCur;
            p.VocalsGain = (float)vocalsCur;
            p.FullGain = (float)Clamp01(0.55 + 0.45 * open + 0.03 * beatPulse * inten);                          

                                                            
            p.CompThresholdDb = (float)(-16 - 6 * open);
            p.CompRatio = (float)(1.5 + 2.0 * drive);

                               
            bool headphones = !t.FirstPerson;                                                                                 
            double cabin = 0.0;
            if (t.InInterior || t.InTunnel) cabin = 0.18;
            else if (t.IsConvertibleOpen) cabin = 0.04;
            else cabin = 0.10;                
            if (t.FirstPerson) cabin += 0.06;
            p.ReverbMix = (float)Clamp(cabin * (0.6 + 0.4 * (1 - open)), 0, 0.30);

                                                                     
            p.Crossfeed = (float)(headphones ? 0.12 : 0.05);

                                                                                    
                                                                          
            p.EngineTexture = (float)Clamp01((0.20 + 0.50 * thrS + 0.35 * rpmS) *
                                             (0.55 + 0.9 * cabin));
            p.RoadTexture = (float)Clamp01((t.SpeedMs / 55.0 + 0.35 * t.WheelSlipMax) *
                                           (0.55 + cabin) * (t.InAir ? 0.2 : 1.0));
            p.WindTexture = (float)Clamp01(Smooth(t.SpeedMs, 12.0, 48.0) *
                                           (t.IsConvertibleOpen ? 1.5 : 0.85) * (0.5 + cabin));
            p.EngineHz = (float)(45 + 110 * rpmS + 25 * thrS);

                                                                                    
                                                                                         
            p.DuckDb = (float)(-Clamp(0.45 * gameDuckMidS + 2.0 * trafficPulse, 0, 10.0));
            p.DriveGainDb = (float)driveGainS;
            p.BrakeDuckDb = (float)(-brakeDuckS);

            Intensity = inten; NoiseLow = nLow; NoiseMid = nMid; NoiseHigh = nHigh;
            BoostMid = curMid;
        }

        private static double QuantizedTarget(double current, double prevTarget, double desired, bool boundary)
        {
                                                                                         
            if (desired < prevTarget - 0.15) return desired;
            if (boundary) return desired;
            return prevTarget;
        }

        public void SetCalibration(double listeningDb)
        {
            ListeningDb = Clamp(listeningDb, 40, 90);
        }
    }
}
