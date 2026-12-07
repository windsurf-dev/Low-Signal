using UnityEngine;

/// <summary>
/// The angler fish's mouth and lure, driven by its RoamingFish: the jaw gapes while it hunts, wide open in a lunge, and
/// snaps shut on a bite; the lure (its LureGlow) turns red while it hunts. The swimming itself is FishSwimMotion's.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RoamingFish))]
public class AnglerLook : MonoBehaviour
{
    [Tooltip("The lower jaw, pivoting at its hinge: rotating it about its X axis opens the mouth.")]
    [SerializeField] private Transform jaw;
    [SerializeField] private LureGlow lure;
    [Tooltip("Jaw angles in degrees, while chasing and while lunging.")]
    [SerializeField, Range(0f, 60f)] private float huntingGape = 16f;
    [SerializeField, Range(0f, 60f)] private float lungeGape = 40f;
    [Tooltip("Degrees per second the jaw opens at; it snaps shut four times as fast.")]
    [SerializeField, Min(1f)] private float gapeSpeed = 160f;
    [SerializeField] private Color huntingTint = new Color(1f, 0.22f, 0.18f);

    private RoamingFish fish;
    private float gape;
    private int bites;

    private void Awake() => fish = GetComponent<RoamingFish>();

    private void LateUpdate()
    {
        if (fish.Bites != bites)
        {
            bites = fish.Bites;
            gape = 0f;
        }
        float want = fish.State == RoamingFish.Mood.Lunge ? lungeGape
            : fish.State == RoamingFish.Mood.Chase ? huntingGape : 0f;
        gape = Mathf.MoveTowards(gape, want, gapeSpeed * (want < gape ? 4f : 1f) * Time.deltaTime);
        if (jaw != null) jaw.localRotation = Quaternion.Euler(gape, 0f, 0f);
        if (lure != null)
        {
            lure.Tint = huntingTint;
            lure.TintAmount = Mathf.MoveTowards(lure.TintAmount, fish.IsHunting ? 1f : 0f, Time.deltaTime * 8f);
        }
    }

    /// <summary>How far open the jaw is, in degrees.</summary>
    public float Gape => gape;
}
