using System;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;
using GTA.UI;
using GTASoundDrive;
using GTASoundDrive.Audio;
public class SoundDriveScript : Script
{
    private const int RadioOffIndex = 255;
    private const int SelfRadioIndex = 17;
    private static string ResolveMusicFolder()
    {
        string configured = Environment.GetEnvironmentVariable("GTASOUNDDRIVE_MUSIC_FOLDER");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Directory.Exists(configured)) Directory.CreateDirectory(configured);
            return configured;
        }
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documents))
        {
            documents = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        }
        string userMusic = Path.Combine(documents, "Rockstar Games", "GTA V", "User Music");
        if (!Directory.Exists(userMusic)) Directory.CreateDirectory(userMusic);
        return userMusic;
    }
    private MusicPlayer music;
    private readonly SoundDriveEngine engine = new SoundDriveEngine();
    private int lastHandle = -1;
    private bool havePrev;
    private double prevVx, prevVy, prevSteer;
    private double aLongS, aLatS, steerRateS;
    private double prevRpm, prevSusp;
    private int prevGear = -1;
    private double gearShiftTimer;
    private bool bypass, debug;
    private string lastTrack = "";
    private double debugTimer;
    private double calibrationDb = 62.0;
    private int brokenWindows;
    private bool convertibleOpen;
    private int lastRescan;
    private string lastPrep = "";
    private int lastRadioRestore;
    private int radioWheelUntil;
    private int radioWheelLastActive;
    private bool radioActive;
    private bool userWantsRadio;
    private bool manualPause;
    private int radioStationIndex = RadioOffIndex;
    private int lastMbuxCarHandle = -1;
    private Vector3 lastMbuxCarPos = Vector3.Zero;
    private bool hasLastMbuxCarPos;
    public SoundDriveScript()
    {
        Interval = 0;
        try
        {
            music = new MusicPlayer(ResolveMusicFolder());
            Tick += OnTick;
            KeyDown += OnKeyDown;
            Aborted += OnAborted;
            Screen.ShowSubtitle("SOUND DRIVE: " + music.TrackCount +
                " tracks. Q=radio  N=next  B=bypass  F7/F8=calibrate  F9=debug", 5000);
        }
        catch (Exception ex)
        {
            Screen.ShowSubtitle("SOUND DRIVE ERROR: " + ex.Message, 10000);
        }
    }
    private void OnKeyDown(object sender, System.Windows.Forms.KeyEventArgs e)
    {
        if (music == null) return;
        if (e.KeyCode == System.Windows.Forms.Keys.Q)
        {
            Ped player = Game.Player.Character;
            Vehicle car = (player != null && player.Exists() && player.IsInVehicle())
                ? player.CurrentVehicle : null;
            if (car != null && car.Exists())
            {
                RestoreRadio(car);
                radioWheelUntil = Environment.TickCount + 1000;
                radioWheelLastActive = Environment.TickCount;
                Screen.ShowSubtitle("GTA RADIO: pick a station, or RADIO OFF for MBUX", 2500);
            }
            else
            {
                Screen.ShowSubtitle("SOUND DRIVE: get in a vehicle to use the radio wheel", 2500);
            }
        }
        if (e.KeyCode == System.Windows.Forms.Keys.P)
        {
            manualPause = !manualPause;
            if (manualPause)
            {
                music.Params.Fade = 0f;
                music.Pause();
                Screen.ShowSubtitle("SOUND DRIVE: paused (P to resume)", 2000);
            }
            else
            {
                Screen.ShowSubtitle("SOUND DRIVE: resumed", 1500);
            }
        }
        if (e.KeyCode == System.Windows.Forms.Keys.N) music.SkipTrack();
        if (e.KeyCode == System.Windows.Forms.Keys.B)
        {
            bypass = !bypass;
            Screen.ShowSubtitle("SOUND DRIVE: " + (bypass ? "BYPASS (static)" : "ADAPTIVE"), 1500);
        }
        if (e.KeyCode == System.Windows.Forms.Keys.F9) debug = !debug;
        if (e.KeyCode == System.Windows.Forms.Keys.F8)
        {
            calibrationDb += 3.0;
            if (calibrationDb > 74.0) calibrationDb = 56.0;
            engine.SetCalibration(calibrationDb);
            Screen.ShowSubtitle("SOUND DRIVE calibration: ListeningDb=" + calibrationDb.ToString("0") +
                "dB (lower=more boost, higher=less)", 2000);
        }
        if (e.KeyCode == System.Windows.Forms.Keys.F7)
        {
            calibrationDb -= 3.0;
            if (calibrationDb < 56.0) calibrationDb = 74.0;
            engine.SetCalibration(calibrationDb);
            Screen.ShowSubtitle("SOUND DRIVE calibration: ListeningDb=" + calibrationDb.ToString("0") +
                "dB (lower=more boost, higher=less)", 2000);
        }
    }
    private void OnTick(object sender, EventArgs e)
    {
        try
        {
        if (music == null) return;
        if (Environment.TickCount - lastRescan > 2000)
        {
            lastRescan = Environment.TickCount;
            music.RescanTracks();
        }
        string prep = music.PrepStatus;
        if (prep != lastPrep)
        {
            lastPrep = prep;
            if (!string.IsNullOrEmpty(prep)) Screen.ShowSubtitle("SOUND DRIVE: " + prep, 2500);
        }
        Ped player = Game.Player.Character;
        Vehicle car = (player != null && player.Exists() && player.IsInVehicle())
            ? player.CurrentVehicle : null;
        if (Game.IsPaused)
        {
            music.Params.Fade = 0f;
            music.Pause();
            return;
        }
        bool screenFadedOut = false;
        try { screenFadedOut = Function.Call<bool>(Hash.IS_SCREEN_FADED_OUT); } catch { }
        if (screenFadedOut)
        {
            music.Params.Fade = 0f;
            music.Pause();
            return;
        }
        bool inVehicle = car != null && car.Exists();
        if (inVehicle && car.Handle != lastHandle)
        {
            lastHandle = car.Handle;
            havePrev = false;
            engine.Reset();
            prevGear = -1;
            gearShiftTimer = 0;
            userWantsRadio = false;
            manualPause = false;
            RestoreRadio(car);
            lastRadioRestore = Environment.TickCount;
            lastMbuxCarHandle = car.Handle;
            hasLastMbuxCarPos = false;
        }
        else if (inVehicle && Environment.TickCount - lastRadioRestore > 5000)
        {
            lastRadioRestore = Environment.TickCount;
            RestoreRadio(car);
        }
        if (Game.IsKeyPressed(System.Windows.Forms.Keys.Q))
        {
            radioWheelUntil = Environment.TickCount + 150;
            radioWheelLastActive = Environment.TickCount;
        }
        if (inVehicle && Environment.TickCount < radioWheelUntil)
            OpenRadioWheelTick(car);
        int station = RadioOffIndex;
        try { station = Function.Call<int>(Hash.GET_PLAYER_RADIO_STATION_INDEX); } catch { }
        bool vehicleRadioFlag = false;
        if (inVehicle)
        {
            try { vehicleRadioFlag = Function.Call<bool>(Hash.IS_VEHICLE_RADIO_ON, car); } catch { }
            if (!vehicleRadioFlag)
            {
                try { vehicleRadioFlag = Function.Call<bool>(Hash.IS_PLAYER_VEH_RADIO_ENABLE); } catch { }
            }
        }
        bool recentWheel = (Environment.TickCount - radioWheelLastActive) < 3000 || Environment.TickCount < radioWheelUntil;
        if (station == RadioOffIndex)
        {
            if (recentWheel) userWantsRadio = false;
        }
        else if (station >= 0)
        {
            if (recentWheel)
            {
                userWantsRadio = true;
            }
            else if (!userWantsRadio)
            {
                if (inVehicle)
                {
                    try { Function.Call(Hash.SET_RADIO_TO_STATION_NAME, "OFF"); } catch { }
                    try { Function.Call(Hash.SET_RADIO_TO_STATION_INDEX, RadioOffIndex); } catch { }
                    try { Function.Call(Hash.SET_VEH_RADIO_STATION, car, "OFF"); } catch { }
                }
                station = RadioOffIndex;
                vehicleRadioFlag = false;
            }
        }
        bool radioOn = userWantsRadio && station != RadioOffIndex && (station >= 0 || vehicleRadioFlag);
        if (radioOn != radioActive)
        {
            radioActive = radioOn;
            engine.Reset();
        }
        radioStationIndex = station;
        bool mbuxSource = !radioActive && !manualPause;
        if (inVehicle && mbuxSource)
        {
            lastMbuxCarHandle = car.Handle;
            try { lastMbuxCarPos = car.Position; hasLastMbuxCarPos = true; } catch { }
        }
        if (!inVehicle)
        {
            havePrev = false;
            lastHandle = -1;
            bool playOutside = false;
            double outsideFactor = 1.0;
            if (mbuxSource && hasLastMbuxCarPos && player != null && player.Exists())
            {
                Vector3 carPos = lastMbuxCarPos;
                try
                {
                    if (lastMbuxCarHandle != -1 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, lastMbuxCarHandle))
                    {
                        carPos = Function.Call<Vector3>(Hash.GET_ENTITY_COORDS, lastMbuxCarHandle, false);
                        lastMbuxCarPos = carPos;
                    }
                }
                catch { }
                Vector3 ppos = player.Position;
                double dx = ppos.X - carPos.X;
                double dy = ppos.Y - carPos.Y;
                double dz = ppos.Z - carPos.Z;
                double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dist <= 30.0)
                {
                    playOutside = true;
                    outsideFactor = dist <= 4.0 ? 0.0 : (dist - 4.0) / 26.0;
                }
            }
            if (playOutside)
            {
                music.StartOrResume();
                Telemetry outside = new Telemetry
                {
                    Dt = Math.Min(Game.LastFrameTime, 0.1f),
                    OutsideCar = true,
                    OutsideCarFactor = outsideFactor
                };
                engine.Update(outside, music.Params, music.CurrentAnalysis, music.CurrentTimeSec, false);
                music.Params.Fade = 1f;
                return;
            }
            music.Params.Fade = 0f;
            music.Pause();
            return;
        }
        if (radioActive || manualPause)
        {
            music.Params.Fade = 0f;
            music.Pause();
            return;
        }
        music.StartOrResume();
        music.Params.Fade = 1f;
        double dt = Math.Min(Game.LastFrameTime, 0.1f);
        if (dt < 0.0005) dt = 0.016;
        Vector3 vel = Vector3.Zero;
        Vector3 fwd = Vector3.Zero;
        Vector3 right = Vector3.Zero;
        double speed = 0;
        double steer = 0;
        try { vel = car.Velocity; } catch { }
        try { fwd = car.ForwardVector; } catch { }
        try { right = car.RightVector; } catch { }
        try { speed = car.Speed; } catch { }
        try { steer = car.SteeringAngle; } catch { }
        double vF = vel.X * fwd.X + vel.Y * fwd.Y;
        double vR = vel.X * right.X + vel.Y * right.Y;
        double impactG = 0;
        if (havePrev)
        {
            double dvx = (vel.X - prevVx), dvy = (vel.Y - prevVy);
            double aLongRaw = (dvx * fwd.X + dvy * fwd.Y) / dt / 9.81;
            double aLatRaw = (dvx * right.X + dvy * right.Y) / dt / 9.81;
            impactG = Math.Sqrt(dvx * dvx + dvy * dvy) / dt / 9.81;
            if (impactG > 12) { impactG = 0; aLongRaw = 0; aLatRaw = 0; }
            double k = 1 - Math.Exp(-dt / 0.12);
            aLongS += (aLongRaw - aLongS) * k;
            aLatS += (aLatRaw - aLatS) * k;
            double sr = Math.Abs(steer - prevSteer) / dt;
            steerRateS += (sr - steerRateS) * (1 - Math.Exp(-dt / 0.15));
        }
        havePrev = true;
        prevVx = vel.X; prevVy = vel.Y; prevSteer = steer;
        double slip = speed > 3 ? Math.Abs(Math.Atan2(vR, Math.Abs(vF))) * 57.2958 : 0;
        double yawRateDegS = 0;
        try
        {
            Vector3 rv = Function.Call<Vector3>(Hash.GET_ENTITY_ROTATION_VELOCITY, car.Handle);
            yawRateDegS = rv.Z;
        }
        catch { }
        double steerAbs = Math.Abs(steer);
        double sharpTurn = Clamp01(Math.Max(Math.Abs(aLatS) / 0.75, Math.Max(Math.Abs(yawRateDegS) / 60.0, steerAbs / 35.0)) * Clamp01(speed / 8.0));
        double driftFactor = Clamp01((Clamp01((slip - 8.0) / 25.0) * 0.7 + Clamp01((Math.Abs(yawRateDegS) - 18.0) / 45.0) * 0.3) * Clamp01(speed / 10.0));
        int gear = 0, highGear = 1;
        double rpm = 0;
        try { rpm = car.CurrentRPM; } catch { }
        double rpmDrop = 0;
        bool gearShifted = false;
        try { gear = car.CurrentGear; } catch { }
        try { highGear = car.HighGear; } catch { highGear = 1; }
        if (prevGear >= 0 && gear != prevGear) { gearShifted = true; gearShiftTimer = 0.25; }
        if (gearShiftTimer > 0) gearShiftTimer -= dt;
        if (dt > 0 && rpm < prevRpm) rpmDrop = (prevRpm - rpm) / Math.Max(0.016, dt) * 0.05;
        rpmDrop = Math.Max(0, Math.Min(1, rpmDrop));
        prevRpm = rpm;
        prevGear = gear;
        double wheelSlipMax = 0, wheelSpinMax = 0, suspDelta = 0, suspCount = 0;
        double surfaceRoughness = 0, surfaceGrip = 1;
        bool onWater = false;
        int wheelCount = 0;
        try
        {
            var wheels = car.Wheels != null ? car.Wheels.GetAllWheels() : null;
            float wheelSpeed = car.WheelSpeed;
            if (wheels != null)
            {
                for (int i = 0; i < wheels.Length; i++)
                {
                    var wh = wheels[i];
                    if (wh == null) continue;
                    wheelCount++;
                    double slipRatio = Math.Abs(wheelSpeed - speed) / Math.Max(3.0, speed);
                    if (slipRatio > wheelSlipMax) wheelSlipMax = slipRatio;
                    if (speed > 2 && wheelSpeed > speed * 1.25)
                        wheelSpinMax = Math.Max(wheelSpinMax, Math.Min(1, (wheelSpeed - speed) / 20.0));
                    if (wh.IsTouchingSurface)
                    {
                        double load = Math.Min(1, wh.StaticForce / 9000.0);
                        suspDelta += Math.Abs(load - 0.5);
                        suspCount++;
                    }
                    ApplySurface((int)wh.SurfaceMaterial, ref surfaceRoughness, ref surfaceGrip, ref onWater);
                }
            }
        }
        catch { }
        if (suspCount > 0) prevSusp = suspDelta / suspCount;
        double suspensionTravel = Clamp01(prevSusp * 1.5);
        wheelSlipMax = Clamp01(wheelSlipMax);
        surfaceRoughness = Clamp01(surfaceRoughness);
        surfaceGrip = Clamp01(surfaceGrip);
        bool burnout = false;
        try { burnout = Function.Call<bool>(Hash.IS_VEHICLE_IN_BURNOUT, car.Handle); } catch { }
        if (burnout) driftFactor = Math.Max(driftFactor, 0.8);
        bool handbrake = false;
        try { handbrake = Function.Call<bool>(Hash.GET_CONTROL_NORMAL, 0, (int)Control.VehicleHandbrake); } catch { }
        double turbo = 0;
        try { turbo = Clamp01(car.Turbo); } catch { }
        double boost = 0;
        try { boost = car.HasRocketBoost && car.IsRocketBoostActive ? 1.0 : 0.0; } catch { }
        bool inInterior = false;
        try
        {
            inInterior = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, car.Handle) != 0 ||
                         Function.Call<bool>(Hash.IS_INTERIOR_SCENE);
        }
        catch { }
        bool inTunnel = false;
        try
        {
            inTunnel = Function.Call<bool>(Hash.IS_AUDIO_SCENE_ACTIVE, "TUNNEL_GENERIC")
                || Function.Call<bool>(Hash.IS_AUDIO_SCENE_ACTIVE, "TUNNELS")
                || Function.Call<bool>(Hash.IS_AUDIO_SCENE_ACTIVE, "TUNNELS_CAR");
        }
        catch { }
        bool firstPerson = false;
        try
        {
            int camMode = Function.Call<int>(Hash.GET_FOLLOW_VEHICLE_CAM_VIEW_MODE);
            firstPerson = (camMode == 4);
        }
        catch { }
        int wanted = 0;
        try { wanted = Game.Player.Wanted.WantedLevel; } catch { }
        bool siren = false;
        try { siren = car.IsSirenActive; } catch { }
        bool inChase = wanted > 0 || siren;
        bool underwater = false;
        try
        {
            underwater = player.IsSwimmingUnderWater || Function.Call<bool>(Hash.IS_ENTITY_IN_WATER, car.Handle);
        }
        catch { }
        bool cutsceneBlocked = false;
        bool cutsceneSkip = false;
        bool missionActive = false;
        bool cutsceneActive = false;
        try { missionActive = Game.IsMissionActive; } catch { }
        try { cutsceneActive = Game.IsCutsceneActive; } catch { }
        try { cutsceneSkip = cutsceneActive || Function.Call<bool>(Hash.IS_CINEMATIC_CAM_RENDERING); } catch { }
        cutsceneBlocked = cutsceneActive || missionActive || screenFadedOut;
        if (cutsceneSkip || underwater)
        {
            havePrev = false;
            return;
        }
        double nearbyTrafficSpeed = 0;
        double passPulse = 0;
        try
        {
            Vehicle[] nearby = World.GetNearbyVehicles(player, 35f);
            double bestDist = 9999;
            for (int i = 0; i < nearby.Length && i < 16; i++)
            {
                Vehicle v2 = nearby[i];
                if (v2 == null || !v2.Exists() || v2.Handle == car.Handle) continue;
                Vector3 relPos = v2.Position - car.Position;
                double d = relPos.Length();
                if (d < 2 || d > 35) continue;
                double localFwd = relPos.X * fwd.X + relPos.Y * fwd.Y;
                double localSide = relPos.X * right.X + relPos.Y * right.Y;
                double absSide = Math.Abs(localSide);
                double absFwd = Math.Abs(localFwd);
                Vector3 rv = v2.Velocity - vel;
                double relSpeed = rv.Length();
                double closing = -(rv.X * (relPos.X / d) + rv.Y * (relPos.Y / d) + rv.Z * (relPos.Z / d));
                if (d < bestDist && d > 4 && d < 25) { bestDist = d; nearbyTrafficSpeed = v2.Speed; }
                if (absSide < 4.5 && absFwd < 8.0 && relSpeed > 8.0)
                {
                    double sideFactor = 1.0 - Clamp01((absSide - 1.5) / 3.0);
                    double fwdFactor = 1.0 - Clamp01(absFwd / 8.0);
                    double speedFactor = Clamp01((relSpeed - 8.0) / 25.0);
                    double closeFactor = 1.0 - Clamp01((d - 3.0) / 20.0);
                    double closingFactor = closing > 0 ? 1.0 : 0.7;
                    double p = sideFactor * fwdFactor * speedFactor * closeFactor * closingFactor;
                    if (p > passPulse) passPulse = p;
                }
            }
        }
        catch { }
        brokenWindows = 0;
        convertibleOpen = false;
        double windOff = 0, engOff = 0, cabinOff = 0, intensityScale = 1.0;
        try
        {
            Model m = car.Model;
            if (m.IsBike || m.IsQuadBike) { windOff += 14; engOff += 6; cabinOff += 4; intensityScale = 1.1; }
            else if (m.IsHelicopter || m.IsPlane) { windOff += 10; engOff += 18; cabinOff += 8; intensityScale = 0.9; }
            else if (m.IsBoat) { windOff += 8; engOff += 8; cabinOff += 6; intensityScale = 0.9; }
            else
            {
                try
                {
                    int cls = Function.Call<int>(Hash.GET_VEHICLE_CLASS, car.Handle);
                    if (cls == 7) { engOff += 4; cabinOff -= 1; intensityScale = 1.15; }
                    else if (cls == 6 || cls == 5) { engOff += 2; intensityScale = 1.1; }
                    else if (cls == 4) { engOff += 3; intensityScale = 1.05; }
                    else if (cls == 2 || cls == 9) { cabinOff += 2; surfaceRoughness = Math.Max(surfaceRoughness, 0.15); }
                    else if (cls == 10 || cls == 11 || cls == 12) { cabinOff += 4; engOff += 2; intensityScale = 0.9; }
                    else if (cls == 1) { cabinOff -= 2; }
                }
                catch { }
                bool convertible = false;
                try { convertible = Function.Call<bool>(Hash.IS_VEHICLE_A_CONVERTIBLE, car, false); } catch { }
                if (convertible)
                {
                    try
                    {
                        int roof = Function.Call<int>(Hash.GET_CONVERTIBLE_ROOF_STATE, car.Handle);
                        convertibleOpen = roof >= 1;
                        if (convertibleOpen) { windOff += 10; cabinOff += 3; }
                    }
                    catch { convertibleOpen = true; windOff += 6; }
                }
                for (int i = 0; i < 4; i++)
                {
                    try { if (!Function.Call<bool>(Hash.IS_VEHICLE_WINDOW_INTACT, car.Handle, i)) brokenWindows++; } catch { }
                }
                windOff += Math.Min(9, brokenWindows * 3);
            }
        }
        catch { }
        float throttle = 0f;
        float brake = 0f;
        bool rain = false;
        try { throttle = Math.Max(0f, Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, (int)Control.VehicleAccelerate)); } catch { }
        try { brake = Math.Max(0f, Function.Call<float>(Hash.GET_CONTROL_NORMAL, 0, (int)Control.VehicleBrake)); } catch { }
        try { rain = Function.Call<float>(Hash.GET_RAIN_LEVEL) > 0.1f; } catch { }
        bool inAir = false;
        double bodyHealth = 0;
        try { inAir = car.IsInAir; } catch { }
        try { bodyHealth = car.BodyHealth; } catch { }
        Telemetry t = new Telemetry
        {
            Dt = dt,
            SpeedMs = speed,
            Rpm = rpm,
            Throttle = throttle,
            Brake = brake,
            AccelLongG = aLongS,
            AccelLatG = aLatS,
            ImpactG = impactG,
            SteerRateDegS = steerRateS,
            SlipAngleDeg = slip,
            YawRateDegS = yawRateDegS,
            SteerAbsDeg = steerAbs,
            SteerSignedDeg = steer,
            PassPulse = passPulse,
            DriftFactor = driftFactor,
            SharpTurn = sharpTurn,
            InAir = inAir,
            Rain = rain,
            BodyHealth = bodyHealth,
            Gear = gear,
            HighGear = highGear,
            GearShifted = gearShifted || gearShiftTimer > 0,
            RpmDrop = rpmDrop,
            WheelSlipMax = wheelSlipMax,
            WheelSpinMax = wheelSpinMax,
            SuspensionTravel = suspensionTravel,
            Burnout = burnout,
            Handbrake = handbrake,
            Turbo = turbo,
            Boost = boost,
            InTunnel = inTunnel,
            InInterior = inInterior,
            IsConvertibleOpen = convertibleOpen,
            BrokenWindows = brokenWindows,
            WantedLevel = wanted,
            SirenActive = siren,
            InChase = inChase,
            FirstPerson = firstPerson,
            Underwater = underwater,
            CutsceneOrMissionBlocked = cutsceneBlocked,
            MissionActive = missionActive,
            NearbyTrafficSpeed = nearbyTrafficSpeed,
            SurfaceRoughness = surfaceRoughness,
            SurfaceGrip = surfaceGrip,
            OnWaterSurface = onWater,
            GameMeasured = music.GameNoiseAvailable,
            GameNoiseLowDb = music.GameNoiseLowDb,
            GameNoiseMidDb = music.GameNoiseMidDb,
            GameNoiseHighDb = music.GameNoiseHighDb,
            OwnOutputLowDb = music.OutputLowDb,
            OwnOutputMidDb = music.OutputMidDb,
            OwnOutputHighDb = music.OutputHighDb,
            WindOffsetDb = windOff,
            EngineOffsetDb = engOff,
            CabinNoiseOffsetDb = cabinOff,
            VehicleIntensityScale = intensityScale
        };
        engine.Update(t, music.Params, music.CurrentAnalysis, music.CurrentTimeSec, bypass);
        string name = music.CurrentTrackName;
        if (name != lastTrack && name.Length > 0)
        {
            lastTrack = name;
            Screen.ShowSubtitle("~b~SOUND DRIVE~s~: " + name, 3000);
        }
        if (debug)
        {
            debugTimer += dt;
            if (debugTimer > 0.25)
            {
                debugTimer = 0;
                Screen.ShowSubtitle(
                    "src=" + (radioActive ? "RADIO" : "MBUX") +
                    " st=" + (radioStationIndex == RadioOffIndex ? "off" :
                              radioStationIndex == SelfRadioIndex ? "self" :
                              radioStationIndex.ToString()) +
                    " I=" + engine.Intensity.ToString("0.00") +
                    " gear=" + gear + " slip=" + wheelSlipMax.ToString("0.00") +
                    " boost=" + engine.BoostMid.ToString("0.0") +
                    " gain=" + music.Params.GainDb.ToString("0.0") +
                    "/" + engine.TargetGainDb.ToString("0.0") + "dB" +
                    " sens=" + engine.SensitivityDbApplied.ToString("0.0") +
                    " accel=" + engine.AccelBoostDbApplied.ToString("0.0") +
                    " drive=" + engine.DriveGainDbApplied.ToString("0.0") +
                    " brake=" + engine.BrakeDuckDbApplied.ToString("0.0") +
                    " tilt=" + music.Params.SideTilt.ToString("0.00") +
                    "\nnoise L/M/H=" + engine.NoiseLow.ToString("0") + "/" +
                    engine.NoiseMid.ToString("0") + "/" + engine.NoiseHigh.ToString("0") +
                    " loud=" + engine.MusicLoudnessDb.ToString("0.0") +
                    "\ncut=" + music.Params.LowpassHz.ToString("0") + "Hz" +
                    " D/B/M/V=" + music.Params.DrumsGain.ToString("0.0") + "/" + music.Params.BassGain.ToString("0.0") + "/" + music.Params.MusicGain.ToString("0.0") + "/" + music.Params.VocalsGain.ToString("0.0") +
                    "\niso=" + engine.IsoLowDb.ToString("0.0") + "/" + engine.IsoMidDb.ToString("0.0") + "/" + engine.IsoHighDb.ToString("0.0") +
                    " game=" + engine.MeasuredMidDb.ToString("0.0") + "dB" +
                    "\nduck L/M/H=" + engine.GameDuckLowDb.ToString("0.0") + "/" + engine.GameDuckMidDb.ToString("0.0") + "/" + engine.GameDuckHighDb.ToString("0.0") +
                    " own L/M/H=" + music.OutputLowDb.ToString("0.0") + "/" + music.OutputMidDb.ToString("0.0") + "/" + music.OutputHighDb.ToString("0.0") +
                    " out=" + music.OutputMode +
                    " " + (bypass ? "BYPASS" : "ADAPTIVE"), 400);
            }
        }
        }
        catch { }
    }
    private static void RestoreRadio(Vehicle car)
    {
        try { Function.Call(Hash.SET_USER_RADIO_CONTROL_ENABLED, true); } catch { }
        try { Function.Call(Hash.SET_AUDIO_FLAG, "FrontendRadioDisabled", 0); } catch { }
        try { Function.Call(Hash.SET_AUDIO_FLAG, "DisableRadioStation", 0); } catch { }
        try { Function.Call(Hash.SET_AUDIO_FLAG, "DisableRadioWheel", 0); } catch { }
        try { Function.Call(Hash.SET_AUDIO_FLAG, "AllowRadioDuringSwitch", 1); } catch { }
        if (car != null && car.Exists())
        {
            try { Function.Call(Hash.SET_VEHICLE_RADIO_ENABLED, car, true); } catch { }
        }
    }
    private static void OpenRadioWheelTick(Vehicle car)
    {
        RestoreRadio(car);
        try
        {
            GTA.Input.Controls.EnableControlActionThisFrame(
                GTA.Input.ControlType.PlayerControl, (GTA.Input.ControlAction)Control.VehicleRadioWheel, true);
            GTA.Input.Controls.EnableControlActionThisFrame(
                GTA.Input.ControlType.PlayerControl, (GTA.Input.ControlAction)Control.RadioWheelUpDown, true);
            GTA.Input.Controls.EnableControlActionThisFrame(
                GTA.Input.ControlType.PlayerControl, (GTA.Input.ControlAction)Control.RadioWheelLeftRight, true);
            GTA.Input.Controls.SetControlNormalNextFrame(
                GTA.Input.ControlType.PlayerControl, (GTA.Input.ControlAction)Control.VehicleRadioWheel, 1f);
        }
        catch { }
    }
    private static double Clamp01(double x) { return x < 0 ? 0 : (x > 1 ? 1 : x); }
    private static void ApplySurface(int materialHash, ref double roughness, ref double grip, ref bool onWater)
    {
        if ((uint)materialHash == (uint)MaterialHash.Water ||
            (uint)materialHash == (uint)MaterialHash.MudUnderwater ||
            (uint)materialHash == (uint)MaterialHash.SandUnderwater ||
            (uint)materialHash == (uint)MaterialHash.Puddle)
        {
            onWater = true;
            roughness = Math.Max(roughness, 0.25);
            grip = Math.Min(grip, 0.45);
            return;
        }
        uint h = (uint)materialHash;
        if (h == (uint)MaterialHash.SandLoose || h == (uint)MaterialHash.SandCompact ||
            h == (uint)MaterialHash.SandTrack || h == (uint)MaterialHash.SandDryDeep ||
            h == (uint)MaterialHash.SandWetDeep ||
            h == (uint)MaterialHash.GravelSmall || h == (uint)MaterialHash.GravelLarge ||
            h == (uint)MaterialHash.GravelDeep || h == (uint)MaterialHash.GravelTrainTrack ||
            h == (uint)MaterialHash.DirtTrack ||
            h == (uint)MaterialHash.MudHard || h == (uint)MaterialHash.MudPothole ||
            h == (uint)MaterialHash.MudSoft || h == (uint)MaterialHash.MudDeep ||
            h == (uint)MaterialHash.GrassLong || h == (uint)MaterialHash.Grass ||
            h == (uint)MaterialHash.GrassShort || h == (uint)MaterialHash.Hay ||
            h == (uint)MaterialHash.Bushes || h == (uint)MaterialHash.Leaves ||
            h == (uint)MaterialHash.Woodchips || h == (uint)MaterialHash.Soil ||
            h == (uint)MaterialHash.Marsh || h == (uint)MaterialHash.MarshDeep)
        {
            roughness = Math.Max(roughness, 0.85);
            grip = Math.Min(grip, 0.65);
            return;
        }
        if (h == (uint)MaterialHash.Ice || h == (uint)MaterialHash.IceTarmac ||
            h == (uint)MaterialHash.SnowLoose || h == (uint)MaterialHash.SnowCompact ||
            h == (uint)MaterialHash.SnowDeep || h == (uint)MaterialHash.SnowTarmac)
        {
            roughness = Math.Max(roughness, 0.5);
            grip = Math.Min(grip, 0.35);
            return;
        }
        roughness = Math.Max(roughness, 0.05);
        grip = Math.Min(grip, 1.0);
    }
    private void OnAborted(object sender, EventArgs e)
    {
        Ped player = Game.Player.Character;
        Vehicle car = (player != null && player.Exists() && player.IsInVehicle())
            ? player.CurrentVehicle : null;
        RestoreRadio(car);
        if (music != null) { music.Dispose(); music = null; }
    }
}
