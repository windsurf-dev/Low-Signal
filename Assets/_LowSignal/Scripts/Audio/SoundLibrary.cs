using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every sound the game plays. The SoundLibrary asset links each to its clips; files are matched by name, so
/// "fish_growl_3.ogg" is one of FishGrowl's variations (see Low Signal > Audio > Rebuild sound library).
/// </summary>
public enum SoundId
{
    None,
    // Interface
    UiClick, UiHover, UiToast, UiDenied, WheelOpen, WheelSelect,
    // Abilities
    SonarPing, ScanSweep, SignalBlip, CamoOn, CamoOff, Boost, LightOn, LightOff,
    // The robot
    LowEnergyAlarm, PowerDown, ThrusterLoop, HoverLoop, Bubbles,
    // Creatures
    FishGrowl, FishBite, LureHum, HuntedSting,
    // Objectives
    DownloadLoop, DownloadDone, FragmentFound, Pickup, Place, Checkpoint,
    // Machinery
    KeypadBeep, AccessGranted, AccessDenied, LightBoxCharge, LightBoxDone, PuzzleReset, DoorServo, RechargeLoop, RechargeDone,
    // Impacts
    MetalHit, MetalClang, WallBreak, Debris, GlassBreak,
    // Ambience
    AmbWater, AmbDeep, AmbCity, AmbRumble, EngineRoomRumble, WreckGroan, DarkSting, BubblesLoop,
    // Added later: kept at the end so the values saved in the library and scenes stay the same.
    // Objective news, and the internal system's transmission after the crash.
    ObjectiveAlert, TransmissionOpen, TransmissionClose, MissionBriefing, WhaleCall,
    // The scout ship's crash in the Shallows intro: through the surface, then into the seabed.
    ShipSplash, ShipCrash,
    // Level 2's transmissions: the wreck scan on arrival, and the city ahead on leaving.
    FreighterBriefing, CityBriefing,
    // CHAFF scrambling a fish: a falling, staticky, dissonant confirmation.
    ChaffScatter,
    // A plastic-bag jelly's sting: a snap and a stuttering, overdriven buzz.
    ElectricShock,
    // The goliath grouper's chase through the entrance cave: its booming roar, and a heartbeat-like pulse looped under it.
    GrouperRoar, ChasePulse,
}

/// <summary>Which volume a sound follows. Interface sounds are never muffled by the water.</summary>
public enum SoundCategory { Interface, Effects, Ambience }

[Serializable]
public class SoundEntry
{
    public SoundId id;
    [Tooltip("One is picked at random each time, so repeated sounds vary.")]
    public AudioClip[] clips = new AudioClip[0];
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Random pitch range. Below 1 slows and deepens a sound, which helps recordings sound like they're underwater.")]
    public Vector2 pitch = Vector2.one;
    public SoundCategory category = SoundCategory.Effects;
    [Tooltip("Heard from where it happens (3D), fading with distance. Off for HUD sounds and the robot's own.")]
    public bool spatial = true;
    [Tooltip("Metres at which a 3D sound has faded out.")]
    [Min(1f)] public float maxDistance = 40f;
    [Tooltip("Run through the underwater low-pass filter.")]
    public bool muffled = true;
}

/// <summary>An area's background sound: a looping bed, extra loops, and one-shots now and then around the listener.</summary>
[Serializable]
public class AreaAmbience
{
    [Tooltip("Scene name, such as Shallows.")]
    public string scene;
    public SoundId bed = SoundId.AmbWater;
    [Range(0f, 1f)] public float bedVolume = 0.6f;
    public SoundId[] layers = new SoundId[0];
    [Range(0f, 1f)] public float layerVolume = 0.35f;
    [Tooltip("Played now and then from a random direction around the listener.")]
    public SoundId[] oneShots = new SoundId[0];
    [Tooltip("Seconds between one-shots, picked at random in this range.")]
    public Vector2 oneShotGap = new Vector2(12f, 30f);
    [Range(0f, 1f)] public float oneShotVolume = 0.5f;
}

/// <summary>
/// The game's sounds and how loud they are. Lives in a Resources folder so GameAudio finds it without any scene setup.
/// </summary>
[CreateAssetMenu(menuName = "Low Signal/Sound Library", fileName = "SoundLibrary")]
public class SoundLibrary : ScriptableObject
{
    public const string ResourcePath = "SoundLibrary";

    [Header("Mix")]
    [Range(0f, 1f)] public float interfaceVolume = 0.8f;
    [Range(0f, 1f)] public float effectsVolume = 1f;
    [Range(0f, 1f)] public float ambienceVolume = 0.8f;
    [Tooltip("Cut-off of the underwater low-pass filter on world sounds, in Hz. Lower is more muffled.")]
    [Range(500f, 22000f)] public float underwaterCutoff = 2600f;

    public List<SoundEntry> sounds = new List<SoundEntry>();
    public List<AreaAmbience> ambiences = new List<AreaAmbience>();

    private Dictionary<SoundId, SoundEntry> lookup;

    public SoundEntry Find(SoundId id)
    {
        if (lookup == null || lookup.Count != sounds.Count)
        {
            lookup = new Dictionary<SoundId, SoundEntry>();
            foreach (SoundEntry entry in sounds)
                if (entry != null) lookup[entry.id] = entry;
        }
        return lookup.TryGetValue(id, out SoundEntry found) ? found : null;
    }

    public AreaAmbience AmbienceFor(string sceneName) => ambiences.Find(a => a.scene == sceneName);

    public float CategoryVolume(SoundCategory category) =>
        category == SoundCategory.Interface ? interfaceVolume : category == SoundCategory.Ambience ? ambienceVolume : effectsVolume;

    private void OnValidate() => lookup = null;
}
