using UnityEngine;
using static HudStyle;

/// <summary>
/// The captain's door: two leaves that slide apart when the robot comes near, once the engine room panel has unlocked
/// it (LevelProgress). While it's locked, coming near shows a toast pointing at the panel, once per approach. A lamp
/// over the door shows red when locked and cyan when unlocked.
/// </summary>
public class CaptainDoor : MonoBehaviour
{
    [SerializeField] private Transform leftLeaf;
    [SerializeField] private Transform rightLeaf;
    [Tooltip("How far each leaf slides, along its local X (left goes -X, right goes +X).")]
    [SerializeField] private float slide = 1.4f;
    [Tooltip("The robot opens it from this close, in metres.")]
    [SerializeField] private float openDistance = 5f;
    [SerializeField] private float speed = 1.6f;
    [SerializeField] private Light lamp;

    private LevelProgress progress;
    private Transform robot;
    private Vector3 leftShut, rightShut;
    private float open;
    private bool wasNear, wasOpening;

    public bool Unlocked => Progress.Has(FreighterFlags.DoorUnlocked);
    /// <summary>0 shut to 1 open.</summary>
    public float Open => open;

    private LevelProgress Progress => progress != null ? progress : progress = LevelProgress.For(this);

    private void Awake()
    {
        if (leftLeaf != null) leftShut = leftLeaf.localPosition;
        if (rightLeaf != null) rightShut = rightLeaf.localPosition;
    }

    private void Update()
    {
        if (robot == null)
        {
            var player = FindFirstObjectByType<UnderwaterSwimController>();
            if (player != null) robot = player.transform;
        }
        bool near = robot != null && (robot.position - transform.position).sqrMagnitude < openDistance * openDistance;
        bool unlocked = Unlocked;
        if (near && !wasNear && !unlocked)
        {
            GameAudio.Play(SoundId.AccessDenied, transform.position);
            HudToast.Show("CAPTAIN'S DOOR", "LOCKED", "The access panel is in the engine room", Red, 3f, null, SoundId.None);
        }
        wasNear = near;

        bool opening = near && unlocked;
        if (opening != wasOpening && (opening ? open < 1f : open > 0f))
            GameAudio.Play(SoundId.DoorServo, transform.position, 0.8f, opening ? 1f : 0.85f);
        wasOpening = opening;
        open = Mathf.MoveTowards(open, opening ? 1f : 0f, Time.deltaTime * speed);
        float eased = Mathf.SmoothStep(0f, 1f, open);
        if (leftLeaf != null) leftLeaf.localPosition = leftShut + Vector3.left * slide * eased;
        if (rightLeaf != null) rightLeaf.localPosition = rightShut + Vector3.right * slide * eased;
        if (lamp != null) lamp.color = unlocked ? Cyan : Red;
    }
}
