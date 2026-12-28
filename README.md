# Azerilla's BodyTracking Mod (ABM)
<img width="2000" height="2000" alt="ABMLOGO" src="https://github.com/user-attachments/assets/4a874005-4c14-4a4d-a56a-be728407e35d" />

Fake body tracking for Gorilla Tag on PC VR. No extra trackers: the body and elbows are estimated from the headset and controllers.

## Install

1. Install BepInEx 5.
2. Download `ABM.Throw.the.folder.and.dll.file.in.plugins.zip` from **Releases** and unpack it into the Gorilla Tag folder.

## Controls

| Input | Action |
| --- | --- |
| Y + B | open calibration, then hold for 4 seconds with arms forward |
| X + A | cancel calibration |
| Computer, ITEMS page, OPTION 3 | body tracking on/off |
| Computer, ITEMS page, Q / DELETE | calibrate / reset calibration |
| F3 | body tracking on/off |
| F9 | same as Y + B, from the keyboard |
| 7 | face cosmetics fix on/off |

Calibration is saved, so you only do it once.

## What the mod sends

- The body rotation is applied to your own rig, so the game itself shows it to everyone in the room.
- Elbows and shoulders are shown only to other ABM users. To find them, the mod sets the player property `ABM`. It then sends them a 12 byte Photon event (code 178), at most 10 times a second while your pose changes and twice a second otherwise.
- Set `SyncElbows = false` in `BepInEx/config/com.azerilla.abm.cfg` to turn both off.
- There are no web requests. `UnityWebRequest` is only used to load the sound files from disk.

## How it hooks into the game

- Harmony patch on `VRRig.PostTick` to pose the rig.
- Harmony patch on the TextMeshPro and UI text setters, to find the computer screen and add the ITEMS page lines.
- A trigger listener on the computer keyboard buttons.

## Build

You need the .NET SDK and Gorilla Tag with BepInEx installed.

```
dotnet build -c Release
```

The build copies the mod into the game and creates `release/ABM.Throw.the.folder.and.dll.file.in.plugins.zip`. If the game is not in the default Steam folder:

```
dotnet build -c Release -p:GamePath="D:\Games\Gorilla Tag"
```

## Warning

Using mods outside modded lobbies can get your account banned. Use it at your own risk.
