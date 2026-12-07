# Low Signal

Open this folder as a Unity project. The editor version is recorded in `ProjectSettings/ProjectVersion.txt`.

## Where to work

```text
Assets/
  _LowSignal/                  Game-owned content
    Scenes/                   UnderwaterCity, the playable city scene
    Scripts/
      Player/                 Movement and the shared energy pool
      Abilities/              Flashlight and future powered abilities
      UI/                     Robot HUD
    World/
      UnderwaterCity/
        Editor/               City construction and repair tools
        Materials/            City materials
        Meshes/               Shared city geometry
        Prefabs/Buildings/    Editable building prefabs and their combined mesh assets
      SeaFloor/               Seafloor models and materials
    Settings/                 Input actions and rendering settings
  Resources/RobotHUD/          Fonts and icons loaded by Resources.Load
  ThirdParty/UnityTemplate/    Starter scene and Unity tutorial content
Packages/                     Package dependency definitions
ProjectSettings/              Shared Unity configuration
```

The HUD is built by `RobotHUD.cs`; its fonts and icons stay under `Resources/RobotHUD` because the script loads them by resource path. `PlayerEnergy.cs` owns shared energy; each ability owns its consumption settings.

Start from `Assets/_LowSignal/Scenes/TitleScreen.unity`. Start Game creates a fresh single-slot save after confirmation if needed; Load Game restores the saved area, player, abilities, items, and guardian puzzle. During gameplay, **Escape** (or controller Start) opens Resume / Load Last Save / Return to Title. New games and area entries autosave as checkpoints. There is no quick-save or pause-menu saving. Manual saving will be available at future recharge stations; additional checkpoints will be placed explicitly later. Returning to title discards progress since the last checkpoint.

A new game opens with the crash intro (`ShallowsCrashIntro`): the scout ship dives through the surface and skids into its wreck, the robot reboots to SIGNAL: LOW, climbs out of the hatch and backs away to the start, where play begins. It plays only after Start Game, never on Load Game, and can't be skipped. It adds itself at runtime and works out its shots from the wreck and the player's start, so the Shallows scene needs no setup; to tune its timing or reboot text, add the component to any object in the Shallows. **Low Signal > Shallows > Preview crash intro** plays it without touching the save. Because the ship moves, `ShallowsCrashIntroBuild` takes static batching off the ship's parts whenever the scene is built or played.

In UnderwaterCity, five roaming fish (`RoamingFish`, on the Arapaima model) patrol the avenues and the fountain plaza; move the points under **07 - Roaming fish and blueprint caches > Patrol routes** to change their paths. The city is dark: its fog swallows most things beyond about 40 m, while a fish sees the robot from 50 m (85 m when its light is on). A fish that sees it turns suspicious, then hunts it: a bite costs 40 energy and knocks the robot back, and a fish that loses sight of it searches, then gives up. The sonar is for fish: a SONAR BLAST ping reveals them within 70 m, through walls, and brings fish within 55 m to look. The SCAN finds the five blueprint caches instead, marking any glowing signal within 45 m as SIGNAL. Two caches are orange data cases; the other three are lure beacons, made to look like the light of the five angler fish that lurk motionless in the dark (`RoamingFish` with `lurk` on, plus `AnglerLook`). A scan marks an angler's lure as a SIGNAL too, so only a sonar ping (FISH) or getting close tells them apart, and an angler strikes as soon as the robot comes within about 10 m, faster than a boost, then swims back to its post. Hold **F** beside a cache to download it; BLUEPRINT RECOVERY counts them, saves include them, and each download is a checkpoint. CAMO unlocks the first time the robot reaches the city: switched on from the ability wheel, it drains a full battery in about 25 s and hides the robot from fish unless it bumps into one; switching on the light or pinging the sonar drops it. **Low Signal > City > Set up roaming fish, anglers and blueprint caches** builds the fish, anglers, caches and their assets once (`RoamingFishSetup.BuildBatch` rebuilds them from scratch), and `RoamingFishValidation.Run` plays the city in batch mode to check all of this. The angler, lure beacon and data case are low-poly Blender models; `Characters/Angler/Blender~/angler_and_lures.py` rebuilds their FBX files (`blender --background --factory-startup --python angler_and_lures.py -- <project folder>`).

Save files are versioned JSON at `Application.persistentDataPath/savegame.json`, with the previous good save at `savegame.json.bak`. `SaveGameService` starts automatically, so scenes require no new components. Use `SaveGameService.Instance.TravelTo(...)` for future area transitions to preserve the departing area's state and autosave at the destination. Scene props remain in their own area; transient motion and sonar cooldowns restart on load. Object identities currently use scene hierarchy paths, so reordering or renaming saved props can invalidate their saved state during development.

City authoring tools are available under **Low Signal > City**. Surface cleanup stores unique geometry in `CitySurfaceMeshes.asset`, tracked through Git LFS, and reuses identical meshes. Do not generate a separate mesh asset for every scene object.

UnderwaterCity's 65 buildings are prefab instances. Each prefab groups its static visuals into Shell, Facade, Roof, and (where present) Interior meshes. New generated city copies reuse this library.

## Local files and samples

`Library`, `Temp`, `Logs`, and `UserSettings` are local Unity files ignored by Git. `LocalArchive` is also ignored: it holds unused terrain samples, unused terrain data, and the retired flashlight meter for recovery, outside Unity's asset imports. It is not required to open or build the game and is not distributed with clones.

The Unity template scene remains in Build Settings with its previous enabled state. It is separate from the playable city scene.

Move assets through Unity's Project window whenever possible. Preserve `.meta` files when moving assets outside the editor: their GUIDs connect scenes, scripts, and materials. City editor scripts also contain asset paths that must match any future folder moves.

Install Git LFS before cloning or pulling large assets (`git lfs install`).
