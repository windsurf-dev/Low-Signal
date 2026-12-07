using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Plays the game's sounds from the SoundLibrary asset (Resources/SoundLibrary), with nothing to set up in scenes:
///  - Play / PlayUI / PlayAt for one-shots, picked from a pool of voices. World sounds are heard from where they happen
///    and pass through an underwater low-pass filter; HUD sounds are flat and clear.
///  - Loop for sounds that run until stopped (thrusters, a charging light box, a lure's hum), optionally following an
///    object, with smoothed volume and pitch.
///  - Each area's ambience (see SoundLibrary.ambiences), cross-faded when the area changes.
///  - Adds RobotAudio to the player, and pauses world sound while the game is paused.
/// </summary>
public static class GameAudio
{
    private static AudioHost host;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => host = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap() => _ = Host;

    private static AudioHost Host
    {
        get
        {
            if (host == null && Application.isPlaying)
            {
                host = new GameObject("Game Audio").AddComponent<AudioHost>();
                Object.DontDestroyOnLoad(host.gameObject);
            }
            return host;
        }
    }

    public static SoundLibrary Library => Host != null ? Host.Library : null;

    /// <summary>A one-shot where something happens. Sounds marked non-spatial in the library play flat instead.</summary>
    public static AudioSource Play(SoundId id, Vector3 position, float volume = 1f, float pitch = 1f) =>
        Host != null ? Host.PlayOneShot(id, position, null, volume, pitch, false) : null;

    /// <summary>A flat one-shot for the HUD and menus. Keeps playing while the game is paused.</summary>
    public static AudioSource PlayUI(SoundId id, float volume = 1f, float pitch = 1f) =>
        Host != null ? Host.PlayOneShot(id, Vector3.zero, null, volume, pitch, true) : null;

    /// <summary>A one-shot that moves with an object, such as a fish's growl.</summary>
    public static AudioSource PlayAt(SoundId id, Transform follow, float volume = 1f, float pitch = 1f) =>
        Host != null && follow != null ? Host.PlayOneShot(id, follow.position, follow, volume, pitch, false) : null;

    /// <summary>
    /// Starts a looping sound. With an object to follow it's heard from there (and stops if the object is destroyed);
    /// without, it plays flat. Stop it with SoundLoop.Stop.
    /// </summary>
    public static SoundLoop Loop(SoundId id, Transform follow = null, float volume = 1f) =>
        Host != null ? Host.StartLoop(id, follow, volume) : null;
}

/// <summary>A looping sound started by GameAudio.Loop. Volume and pitch changes are smoothed.</summary>
public sealed class SoundLoop
{
    internal AudioSource Source;
    internal Transform Follow;
    internal bool Following;
    internal SoundEntry Entry;
    internal float Level;
    internal float TargetLevel = 1f;
    internal float FadeSpeed = 4f;
    internal float TargetPitch = 1f;
    internal bool Stopping;

    /// <summary>0 to 1, on top of the library's volume.</summary>
    public float Volume { get => TargetLevel; set => TargetLevel = Mathf.Clamp01(value); }
    public float Pitch { get => TargetPitch; set => TargetPitch = Mathf.Clamp(value, 0.1f, 3f); }
    public bool Alive => Source != null;

    /// <summary>Fades out over the given seconds, then frees the voice.</summary>
    public void Stop(float fadeSeconds = 0.3f)
    {
        Stopping = true;
        TargetLevel = 0f;
        FadeSpeed = 1f / Mathf.Max(0.01f, fadeSeconds);
    }
}

/// <summary>GameAudio's object: owns the voices, the loops and the ambience. Lives across scene loads.</summary>
[DefaultExecutionOrder(1000)]
public sealed class AudioHost : MonoBehaviour
{
    private const int VoiceCount = 32;
    private const float RepeatGap = 0.04f;
    private const string VolumeKey = "LowSignal.MasterVolume";

    private sealed class Voice
    {
        public AudioSource Source;
        public AudioLowPassFilter Filter;
        public Transform Follow;
        public bool Following;
        public float Started;
    }

    public SoundLibrary Library { get; private set; }

    private readonly List<Voice> voices = new List<Voice>();
    private readonly List<SoundLoop> loops = new List<SoundLoop>();
    private readonly Dictionary<SoundId, float> lastPlayed = new Dictionary<SoundId, float>();
    private readonly List<SoundLoop> ambienceLoops = new List<SoundLoop>();
    private AreaAmbience ambience;
    private float nextOneShot;
    private int sceneHandle = -1;
    private float nextPlayerCheck;

    private void Awake()
    {
        Library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcePath);
        if (Library == null) Debug.LogWarning("No SoundLibrary in a Resources folder; the game will be silent. Run Low Signal > Audio > Rebuild sound library.");
        AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
        for (int i = 0; i < VoiceCount; i++) voices.Add(NewVoice("Voice " + i));
    }

    private Voice NewVoice(string voiceName)
    {
        var go = new GameObject(voiceName);
        go.transform.SetParent(transform, false);
        var voice = new Voice { Source = go.AddComponent<AudioSource>(), Filter = go.AddComponent<AudioLowPassFilter>() };
        voice.Source.playOnAwake = false;
        voice.Source.dopplerLevel = 0f;
        voice.Source.rolloffMode = AudioRolloffMode.Linear;
        voice.Filter.lowpassResonanceQ = 1f;
        voice.Filter.enabled = false;
        return voice;
    }

    private void Configure(AudioSource source, AudioLowPassFilter filter, SoundEntry entry, bool flat)
    {
        bool spatial = entry.spatial && !flat;
        source.spatialBlend = spatial ? 1f : 0f;
        source.maxDistance = entry.maxDistance;
        source.minDistance = Mathf.Max(1f, entry.maxDistance * 0.08f);
        source.ignoreListenerPause = entry.category == SoundCategory.Interface;
        filter.enabled = entry.muffled && entry.category != SoundCategory.Interface;
        filter.cutoffFrequency = Library.underwaterCutoff;
    }

    private AudioClip PickClip(SoundEntry entry)
    {
        if (entry == null || entry.clips == null || entry.clips.Length == 0) return null;
        return entry.clips[Random.Range(0, entry.clips.Length)];
    }

    private float EntryVolume(SoundEntry entry) => entry.volume * Library.CategoryVolume(entry.category);

    public AudioSource PlayOneShot(SoundId id, Vector3 position, Transform follow, float volume, float pitch, bool flat)
    {
        if (Library == null || id == SoundId.None) return null;
        SoundEntry entry = Library.Find(id);
        AudioClip clip = PickClip(entry);
        if (clip == null) return null;
        // The same sound fired many times in one moment (a scan finding a dozen signals) plays once.
        if (lastPlayed.TryGetValue(id, out float last) && Time.unscaledTime - last < RepeatGap) return null;
        lastPlayed[id] = Time.unscaledTime;

        Voice voice = null;
        foreach (Voice v in voices)
            if (!v.Source.isPlaying) { voice = v; break; }
        if (voice == null)
        {
            // Every voice is busy: take over the one that has played longest.
            voice = voices[0];
            foreach (Voice v in voices)
                if (v.Started < voice.Started) voice = v;
        }
        Configure(voice.Source, voice.Filter, entry, flat);
        voice.Source.transform.position = position;
        voice.Follow = follow;
        voice.Following = follow != null;
        voice.Started = Time.unscaledTime;
        voice.Source.clip = clip;
        voice.Source.loop = false;
        voice.Source.volume = Mathf.Clamp01(EntryVolume(entry) * volume);
        voice.Source.pitch = Random.Range(entry.pitch.x, entry.pitch.y) * pitch;
        voice.Source.Play();
        return voice.Source;
    }

    public SoundLoop StartLoop(SoundId id, Transform follow, float volume)
    {
        if (Library == null || id == SoundId.None) return null;
        SoundEntry entry = Library.Find(id);
        AudioClip clip = PickClip(entry);
        if (clip == null) return null;
        var go = new GameObject("Loop " + id);
        go.transform.SetParent(transform, false);
        if (follow != null) go.transform.position = follow.position;
        var source = go.AddComponent<AudioSource>();
        var filter = go.AddComponent<AudioLowPassFilter>();
        source.playOnAwake = false;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        filter.lowpassResonanceQ = 1f;
        Configure(source, filter, entry, follow == null);
        source.clip = clip;
        source.loop = true;
        source.volume = 0f;
        float basePitch = Random.Range(entry.pitch.x, entry.pitch.y);
        source.pitch = basePitch;
        // Start loops at a random point so two of the same don't sound in step.
        source.time = Random.Range(0f, clip.length * 0.9f);
        source.Play();
        var loop = new SoundLoop { Source = source, Follow = follow, Following = follow != null, Entry = entry, TargetLevel = Mathf.Clamp01(volume), TargetPitch = basePitch };
        loops.Add(loop);
        return loop;
    }

    private void Update()
    {
        AudioListener.pause = SaveGameService.IsPaused;
        float dt = Time.unscaledDeltaTime;

        foreach (Voice voice in voices)
        {
            if (!voice.Following || !voice.Source.isPlaying) continue;
            if (voice.Follow == null) { voice.Source.Stop(); voice.Following = false; continue; }
            voice.Source.transform.position = voice.Follow.position;
        }

        for (int i = loops.Count - 1; i >= 0; i--)
        {
            SoundLoop loop = loops[i];
            if (loop.Source == null) { loops.RemoveAt(i); continue; }
            if (loop.Following && loop.Follow == null) loop.Stop(0.2f);
            else if (loop.Following) loop.Source.transform.position = loop.Follow.position;
            loop.Level = Mathf.MoveTowards(loop.Level, loop.TargetLevel, dt * loop.FadeSpeed);
            loop.Source.volume = Mathf.Clamp01(loop.Level * EntryVolume(loop.Entry));
            loop.Source.pitch = Mathf.MoveTowards(loop.Source.pitch, loop.TargetPitch, dt * 2f);
            if (loop.Stopping && loop.Level <= 0f)
            {
                Destroy(loop.Source.gameObject);
                loop.Source = null;
                loops.RemoveAt(i);
            }
        }

        Scene active = SceneManager.GetActiveScene();
        if (active.handle != sceneHandle)
        {
            sceneHandle = active.handle;
            StartAmbience(active.name);
            nextPlayerCheck = 0f;
        }
        UpdateOneShots();

        if (Time.unscaledTime >= nextPlayerCheck)
        {
            nextPlayerCheck = Time.unscaledTime + 1f;
            var player = FindFirstObjectByType<UnderwaterSwimController>();
            if (player != null && player.GetComponent<RobotAudio>() == null) player.gameObject.AddComponent<RobotAudio>();
        }
    }

    // ---------- Ambience ----------

    private void StartAmbience(string sceneName)
    {
        foreach (SoundLoop loop in ambienceLoops) loop.Stop(2f);
        ambienceLoops.Clear();
        ambience = Library != null ? Library.AmbienceFor(sceneName) : null;
        if (ambience == null) return;
        AddAmbienceLoop(ambience.bed, ambience.bedVolume);
        foreach (SoundId layer in ambience.layers) AddAmbienceLoop(layer, ambience.layerVolume);
        nextOneShot = Time.time + Random.Range(ambience.oneShotGap.x, ambience.oneShotGap.y) * 0.5f;
    }

    private void AddAmbienceLoop(SoundId id, float volume)
    {
        SoundLoop loop = StartLoop(id, null, volume);
        if (loop == null) return;
        loop.FadeSpeed = 0.5f;
        ambienceLoops.Add(loop);
    }

    private void UpdateOneShots()
    {
        if (ambience == null || ambience.oneShots.Length == 0 || Time.time < nextOneShot) return;
        nextOneShot = Time.time + Random.Range(ambience.oneShotGap.x, Mathf.Max(ambience.oneShotGap.x, ambience.oneShotGap.y));
        AudioListener listener = FindFirstObjectByType<AudioListener>();
        if (listener == null) return;
        // Somewhere off in the dark, so it comes from a direction.
        Vector3 offset = Random.onUnitSphere;
        offset.y *= 0.3f;
        Vector3 at = listener.transform.position + offset.normalized * Random.Range(12f, 28f);
        PlayOneShot(ambience.oneShots[Random.Range(0, ambience.oneShots.Length)], at, null, ambience.oneShotVolume, 1f, false);
    }
}
