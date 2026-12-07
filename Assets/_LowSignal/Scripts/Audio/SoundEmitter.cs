using UnityEngine;

/// <summary>
/// Plays a looping sound from this spot for as long as it's enabled: an engine room's rumble, a humming machine.
/// How far it carries is the sound's own setting in the SoundLibrary.
/// </summary>
public class SoundEmitter : MonoBehaviour
{
    [SerializeField] private SoundId sound = SoundId.EngineRoomRumble;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;

    private SoundLoop loop;

    private void OnEnable()
    {
        // GameAudio's host may not be up yet on the first frame of a scene; Update retries.
        loop = GameAudio.Loop(sound, transform, volume);
    }

    private void Update()
    {
        if (loop == null || !loop.Alive) loop = GameAudio.Loop(sound, transform, volume);
    }

    private void OnDisable()
    {
        loop?.Stop(0.5f);
        loop = null;
    }
}
