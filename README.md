# MBUX Sound MOD

An adaptive GTA V soundtrack that behaves like a modern car sound system. Drop in any MP3/WAV and the music changes arrangement, filtering, and spatial balance with the car, while game audio stays audible.

## Requirements

- GTA V
- ScriptHookV and ScriptHookVDotNet3 installed in the GTA V folder
- .NET Framework 4.8
- Visual Studio to build from source (or use prebuilt DLLs)

`lib/ScriptHookVDotNet3.dll` is included only so the project compiles on any machine. The live copy must remain in the GTA V root folder.

## Build

1. Restore NuGet packages:

   ```bat
   nuget restore GTASoundDrive.Audio\packages.config -PackagesDirectory packages
   ```

   Visual Studio also restores these automatically.

2. Build `GTASoundDrive.Game.slnx` in Release.

3. Copy the DLLs from `GTASoundDrive.Game\bin\Release` into your GTA V `scripts\GTASoundDrive` folder. Do not copy `ScriptHookVDotNet3.dll` there; it stays in the GTA V root.

## Music folder

Default folder:

```text
%USERPROFILE%\Documents\Rockstar Games\GTA V\User Music
```

The folder is created automatically if it does not exist. Drop `.mp3` or `.wav` files there. No JSON sidecar or manual preprocessing is required.

To use a different folder, set the environment variable `GTASOUNDDRIVE_MUSIC_FOLDER` to its full path before starting the game.

Optional real stems can still be placed in:

```text
<User Music>\htdemucs\<trackname>\drums.wav
<User Music>\htdemucs\<trackname>\bass.wav
<User Music>\htdemucs\<trackname>\other.wav
<User Music>\htdemucs\<trackname>\vocals.wav
```

Without those, quick frequency-band stems are generated in the background.

## Controls

- `Q` - open the in-game radio wheel
- `P` - pause / resume MBUX
- `N` - next track
- `B` - bypass adaptive processing
- `F7` / `F8` - calibration down / up
- `F9` - debug overlay

The soundtrack only plays while you are in a vehicle. It pauses automatically in the ESC/pause menu and when GTA V loses focus.

## Radio

The GTA V radio wheel is left enabled. Selecting any radio station, including Self Radio, pauses the mod's own playlist so only one soundtrack plays. Switch the radio to `OFF` to resume MBUX tracks. If the music folder is empty, the mod stays idle and the in-game radio works normally.

GTA V does not expose per-radio volume, EQ, or filter controls to mods. MBUX processing therefore applies to the tracks played by this mod; game radio audio is detected and handed off cleanly instead of being layered on top.

## Notes

Music is kept below measured game audio using WASAPI loopback. Steering/drifting shifts level and tone between the left and right ears, while speed and acceleration lift the music and braking lowers it.
