using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds Resources/SoundLibrary.asset from the clips in Audio/Synth, Audio/Recorded and Audio/Voice. A file's name says which sound
/// it belongs to ("fish_growl_3" is a FishGrowl), so adding a variation is just dropping in another numbered file and
/// running this again. Settings already tuned in the asset (volume, pitch, distance...) are kept; only new sounds get
/// the defaults below. Also sets the clips' import settings: mono, Vorbis, streamed if long.
/// </summary>
public static class SoundLibrarySetup
{
    private const string AudioRoot = "Assets/_LowSignal/Audio";
    private const string LibraryPath = AudioRoot + "/Resources/SoundLibrary.asset";

    private struct Default
    {
        public float Volume, PitchMin, PitchMax, Distance;
        public SoundCategory Category;
        public bool Spatial, Muffled;
    }

    private static Default Ui(float volume) => new Default { Volume = volume, PitchMin = 1, PitchMax = 1, Category = SoundCategory.Interface, Distance = 40 };
    private static Default Own(float volume, bool muffled = false, float pitchMin = 1, float pitchMax = 1) =>
        new Default { Volume = volume, PitchMin = pitchMin, PitchMax = pitchMax, Category = SoundCategory.Effects, Muffled = muffled, Distance = 40 };
    private static Default World(float volume, float distance, float pitchMin = 1, float pitchMax = 1, SoundCategory category = SoundCategory.Effects) =>
        new Default { Volume = volume, PitchMin = pitchMin, PitchMax = pitchMax, Category = category, Spatial = true, Muffled = true, Distance = distance };
    private static Default Bed(float volume) => new Default { Volume = volume, PitchMin = 1, PitchMax = 1, Category = SoundCategory.Ambience, Distance = 40 };

    // Recordings are pitched down (deeper and slower), which sells them as big and underwater.
    private static readonly Dictionary<SoundId, Default> Defaults = new Dictionary<SoundId, Default>
    {
        { SoundId.UiClick, Ui(0.6f) }, { SoundId.UiHover, Ui(0.3f) }, { SoundId.UiToast, Ui(0.55f) }, { SoundId.UiDenied, Ui(0.6f) },
        { SoundId.WheelOpen, Ui(0.5f) }, { SoundId.WheelSelect, Ui(0.4f) }, { SoundId.SignalBlip, Ui(0.3f) },
        { SoundId.ObjectiveAlert, Ui(0.6f) }, { SoundId.TransmissionOpen, Ui(0.5f) }, { SoundId.TransmissionClose, Ui(0.45f) },
        // The voice is the robot's own system, so it is clear rather than muffled, and pauses with the game.
        { SoundId.MissionBriefing, Own(0.95f) }, { SoundId.FreighterBriefing, Own(0.95f) }, { SoundId.CityBriefing, Own(0.95f) },
        // The intro's crash: flat, so it plays in full whichever shot the camera is on, but muffled like the world.
        { SoundId.ShipSplash, Own(0.8f, true) }, { SoundId.ShipCrash, Own(1f, true) },
        { SoundId.LowEnergyAlarm, Ui(0.45f) }, { SoundId.Checkpoint, Ui(0.6f) }, { SoundId.KeypadBeep, Ui(0.5f) },
        { SoundId.AccessGranted, Ui(0.6f) }, { SoundId.AccessDenied, Ui(0.6f) },
        { SoundId.SonarPing, Own(0.5f) }, { SoundId.ScanSweep, Own(0.35f) }, { SoundId.CamoOn, Own(0.4f) }, { SoundId.CamoOff, Own(0.35f) }, { SoundId.ChaffScatter, Own(0.6f) }, { SoundId.ElectricShock, Own(0.7f) }, { SoundId.GrouperRoar, Own(0.9f) }, { SoundId.ChasePulse, Own(0.55f) },
        { SoundId.Boost, Own(0.55f, false, 0.95f, 1.05f) }, { SoundId.LightOn, Own(0.3f) }, { SoundId.LightOff, Own(0.28f) },
        { SoundId.PowerDown, Own(0.8f) }, { SoundId.ThrusterLoop, Own(0.45f, true) }, { SoundId.HoverLoop, Own(0.25f, true) },
        { SoundId.HuntedSting, Own(0.6f) }, { SoundId.DownloadLoop, Own(0.45f) }, { SoundId.DownloadDone, Own(0.6f) },
        { SoundId.FragmentFound, Own(0.6f) }, { SoundId.Pickup, Own(0.5f) }, { SoundId.Place, Own(0.5f) }, { SoundId.RechargeDone, Own(0.6f) },
        { SoundId.Bubbles, World(0.6f, 25, 0.8f, 1.2f) },
        { SoundId.FishGrowl, World(1f, 60, 0.55f, 0.75f) }, { SoundId.FishBite, World(1f, 30, 0.8f, 0.95f) },
        { SoundId.LureHum, World(0.5f, 14, 0.95f, 1.05f) },
        { SoundId.LightBoxCharge, World(0.6f, 20) }, { SoundId.LightBoxDone, World(0.8f, 30) }, { SoundId.PuzzleReset, World(0.8f, 30) },
        { SoundId.DoorServo, World(0.9f, 35, 0.95f, 1.05f) }, { SoundId.RechargeLoop, World(0.6f, 12) },
        { SoundId.MetalHit, World(0.9f, 30, 0.7f, 0.9f) }, { SoundId.MetalClang, World(0.8f, 45, 0.6f, 0.8f) },
        { SoundId.WallBreak, World(1f, 60, 0.7f, 0.85f) }, { SoundId.Debris, World(0.8f, 40, 0.7f, 0.9f) },
        { SoundId.GlassBreak, World(0.9f, 50, 0.8f, 0.9f) }, { SoundId.WhaleCall, World(0.9f, 150, 0.9f, 1.05f, SoundCategory.Ambience) },
        { SoundId.AmbWater, Bed(0.6f) }, { SoundId.AmbDeep, Bed(0.65f) }, { SoundId.AmbCity, Bed(0.65f) },
        { SoundId.AmbRumble, Bed(0.5f) }, { SoundId.BubblesLoop, Bed(0.35f) },
        { SoundId.EngineRoomRumble, World(0.7f, 45, 0.8f, 0.8f, SoundCategory.Ambience) },
        { SoundId.WreckGroan, World(0.7f, 80, 0.6f, 0.8f, SoundCategory.Ambience) },
        { SoundId.DarkSting, World(0.5f, 60, 0.6f, 0.8f, SoundCategory.Ambience) },
    };

    private static List<AreaAmbience> DefaultAmbiences() => new List<AreaAmbience>
    {
        new AreaAmbience { scene = "TitleScreen", bed = SoundId.AmbDeep, bedVolume = 0.5f },
        new AreaAmbience { scene = "Shallows", bed = SoundId.AmbWater, bedVolume = 0.6f, layers = new[] { SoundId.BubblesLoop }, layerVolume = 0.25f,
            oneShots = new[] { SoundId.Bubbles }, oneShotGap = new Vector2(4f, 10f), oneShotVolume = 0.5f },
        new AreaAmbience { scene = "DeepReach", bed = SoundId.AmbDeep, bedVolume = 0.65f, layers = new[] { SoundId.AmbRumble }, layerVolume = 0.3f,
            oneShots = new[] { SoundId.WreckGroan, SoundId.DarkSting, SoundId.Bubbles }, oneShotGap = new Vector2(14f, 32f), oneShotVolume = 0.6f },
        new AreaAmbience { scene = "UnderwaterCity", bed = SoundId.AmbCity, bedVolume = 0.65f, layers = new[] { SoundId.AmbRumble }, layerVolume = 0.25f,
            oneShots = new[] { SoundId.DarkSting, SoundId.WreckGroan }, oneShotGap = new Vector2(18f, 40f), oneShotVolume = 0.5f },
    };

    [MenuItem("Low Signal/Audio/Rebuild sound library")]
    public static void Rebuild()
    {
        var clips = new Dictionary<SoundId, List<AudioClip>>();
        var unmatched = new List<string>();
        foreach (string folder in new[] { AudioRoot + "/Synth", AudioRoot + "/Recorded", AudioRoot + "/Voice" })
        {
            if (!AssetDatabase.IsValidFolder(folder)) continue;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ConfigureImport(path);
                string stem = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"_\d+$", "");
                string pascal = string.Concat(stem.Split('_').Where(p => p.Length > 0).Select(p => char.ToUpperInvariant(p[0]) + p.Substring(1)));
                if (!Enum.TryParse(pascal, out SoundId id) || id == SoundId.None) { unmatched.Add(path); continue; }
                if (!clips.TryGetValue(id, out var list)) clips[id] = list = new List<AudioClip>();
                list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
            }
        }

        if (!AssetDatabase.IsValidFolder(AudioRoot + "/Resources")) AssetDatabase.CreateFolder(AudioRoot, "Resources");
        var library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
        if (library == null)
        {
            library = ScriptableObject.CreateInstance<SoundLibrary>();
            AssetDatabase.CreateAsset(library, LibraryPath);
        }

        var missing = new List<SoundId>();
        foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
        {
            if (id == SoundId.None) continue;
            SoundEntry entry = library.sounds.Find(e => e.id == id);
            if (entry == null)
            {
                entry = new SoundEntry { id = id };
                if (Defaults.TryGetValue(id, out Default d))
                {
                    entry.volume = d.Volume;
                    entry.pitch = new Vector2(d.PitchMin, d.PitchMax);
                    entry.category = d.Category;
                    entry.spatial = d.Spatial;
                    entry.maxDistance = d.Distance;
                    entry.muffled = d.Muffled;
                }
                library.sounds.Add(entry);
            }
            entry.clips = clips.TryGetValue(id, out var found) ? found.OrderBy(c => c.name).ToArray() : new AudioClip[0];
            if (entry.clips.Length == 0) missing.Add(id);
        }
        library.sounds.Sort((a, b) => a.id.CompareTo(b.id));
        if (library.ambiences.Count == 0) library.ambiences = DefaultAmbiences();
        EditorUtility.SetDirty(library);
        AssetDatabase.SaveAssets();

        foreach (string path in unmatched) Debug.LogWarning("Sound file matches no SoundId, so it isn't used: " + path);
        if (missing.Count > 0) Debug.LogWarning("Sounds with no clips yet (silent): " + string.Join(", ", missing));
        Debug.Log($"SOUND_LIBRARY_PASS: {library.sounds.Count(e => e.clips.Length > 0)} sounds with clips, {clips.Values.Sum(l => l.Count)} clips, {library.ambiences.Count} area ambiences.");
    }

    public static void RebuildBatch()
    {
        try { Rebuild(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    private static void ConfigureImport(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null) return;
        long bytes = new FileInfo(path).Length;
        bool longClip = bytes > 600_000;
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        var wanted = settings;
        wanted.loadType = longClip ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
        wanted.compressionFormat = AudioCompressionFormat.Vorbis;
        wanted.quality = 0.7f;
        wanted.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
        wanted.sampleRateOverride = 44100;
        bool changed = !importer.forceToMono || importer.loadInBackground != longClip ||
                       settings.loadType != wanted.loadType || settings.compressionFormat != wanted.compressionFormat ||
                       !Mathf.Approximately(settings.quality, wanted.quality) || settings.sampleRateSetting != wanted.sampleRateSetting ||
                       settings.sampleRateOverride != wanted.sampleRateOverride;
        if (!changed) return;
        importer.forceToMono = true;
        importer.loadInBackground = longClip;
        importer.defaultSampleSettings = wanted;
        importer.SaveAndReimport();
    }
}
