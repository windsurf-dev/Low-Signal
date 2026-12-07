using UnityEngine;

/// <summary>
/// The robot's own running sounds. GameAudio adds it to the player, so no scene needs it set up:
/// a quiet servo hum while hovering (louder as it moves), jet wash while swimming (rising with speed), a burst of
/// bubbles when the jets kick in, and silence once the power has failed.
/// </summary>
[DisallowMultipleComponent]
public class RobotAudio : MonoBehaviour
{
    [Tooltip("Speed, in metres per second, at which the swim jets sound flat out.")]
    [SerializeField, Min(0.1f)] private float fullJetSpeed = 12f;
    [Tooltip("Speed at which the hover hum is at its loudest.")]
    [SerializeField, Min(0.1f)] private float fullHoverSpeed = 4.5f;

    private UnderwaterSwimController controller;
    private Rigidbody body;
    private PowerFailure power;
    private SoundLoop jets;
    private SoundLoop hum;

    private void Start()
    {
        controller = GetComponent<UnderwaterSwimController>();
        body = GetComponent<Rigidbody>();
        power = GetComponent<PowerFailure>();
        jets = GameAudio.Loop(SoundId.ThrusterLoop, transform, 0f);
        hum = GameAudio.Loop(SoundId.HoverLoop, transform, 0f);
        if (controller != null) controller.ModeChanged += OnModeChanged;
        pickup = GetComponent<PlayerPickup>();
        if (pickup != null)
        {
            pickup.ItemPickedUp += PickedUp;
            pickup.ItemPlaced += Placed;
        }
    }

    private PlayerPickup pickup;
    private void PickedUp(PickupItem item) => GameAudio.Play(SoundId.Pickup, transform.position);
    private void Placed(PickupItem item) => GameAudio.Play(SoundId.Place, transform.position);

    private void OnDestroy()
    {
        if (controller != null) controller.ModeChanged -= OnModeChanged;
        if (pickup != null)
        {
            pickup.ItemPickedUp -= PickedUp;
            pickup.ItemPlaced -= Placed;
        }
        jets?.Stop(0.2f);
        hum?.Stop(0.2f);
    }

    private void OnModeChanged(UnderwaterSwimController.MovementMode mode)
    {
        if (mode == UnderwaterSwimController.MovementMode.Swim && Alive)
            GameAudio.Play(SoundId.Bubbles, transform.position, 0.8f);
    }

    private bool Alive => (power == null || !power.IsDead) && controller != null && controller.enabled;

    private void Update()
    {
        if (jets == null || hum == null) return;
        float speed = body != null ? body.linearVelocity.magnitude : 0f;
        bool alive = Alive;
        bool swimming = alive && controller.IsSwimming;
        float jet = Mathf.Clamp01(speed / fullJetSpeed);
        jets.Volume = swimming ? Mathf.Lerp(0.35f, 1f, jet) : 0f;
        jets.Pitch = Mathf.Lerp(0.85f, 1.2f, jet);
        hum.Volume = alive && !swimming ? Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(speed / fullHoverSpeed)) : 0f;
        hum.Pitch = Mathf.Lerp(0.95f, 1.1f, Mathf.Clamp01(speed / fullHoverSpeed));
    }
}
