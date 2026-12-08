using UnityEngine;

/// <summary>
/// One of the crew quarters' light boxes: hold the robot's LIGHT on its face and it charges, its lamp brightening and a
/// hum rising, until it locks on, full. The CrewLocker checks the order they were charged in (the stripes painted beside
/// each box give it away); the wrong order makes them all fizzle out and start again.
/// </summary>
public class LightBox : MonoBehaviour
{
    [Tooltip("Its place in the right order: 1, 2 or 3 (the stripes painted beside it).")]
    [SerializeField, Min(1)] private int order = 1;
    [Tooltip("Seconds of steady light to charge it.")]
    [SerializeField, Min(0.1f)] private float chargeSeconds = 1.6f;
    [SerializeField] private Light lamp;
    [SerializeField] private Renderer face;
    [SerializeField] private Color litColour = new Color(1f, 0.82f, 0.45f);
    [Tooltip("Furthest the beam charges it from, in metres, however far the LIGHT reaches.")]
    [SerializeField, Min(1f)] private float maxDistance = 20f;

    private CrewLocker locker;
    private Flashlight torch;
    private Transform robot;
    private SoundLoop hum;
    private MaterialPropertyBlock block;
    private float flicker;

    public int Order => order;
    /// <summary>0 to 1.</summary>
    public float Charge { get; private set; }
    public bool Charged { get; private set; }
    /// <summary>Whether the robot's beam was on it at the last check.</summary>
    public bool Lit { get; private set; }

    public void Attach(CrewLocker owner) => locker = owner;

    private void Awake() => block = new MaterialPropertyBlock();

    private void OnDisable()
    {
        hum?.Stop(0.1f);
        hum = null;
    }

    private void Update()
    {
        if (torch == null)
        {
            var player = FindFirstObjectByType<UnderwaterSwimController>();
            if (player != null) { torch = player.GetComponent<Flashlight>(); robot = player.transform; }
        }
        Lit = !Charged && locker != null && !locker.Solved && InBeam();
        if (Lit)
        {
            Charge = Mathf.Min(1f, Charge + Time.deltaTime / chargeSeconds);
            if (hum == null) hum = GameAudio.Loop(SoundId.LightBoxCharge, transform);
            if (hum != null) hum.Pitch = Mathf.Lerp(0.7f, 1.5f, Charge);
            if (Charge >= 1f)
            {
                Charged = true;
                locker.OnCharged(this);
            }
        }
        else if (!Charged)
            Charge = Mathf.MoveTowards(Charge, 0f, Time.deltaTime * 0.35f);
        if (!Lit && hum != null) { hum.Stop(0.15f); hum = null; }
        flicker = Mathf.MoveTowards(flicker, 0f, Time.deltaTime);
        ShowLevel();
    }

    /// <summary>True when the LIGHT is on, the box is inside its cone and range, and nothing is in between.</summary>
    private bool InBeam()
    {
        if (torch == null || !torch.IsOn || torch.Beam == null) return false;
        Transform beam = torch.Beam.transform;
        Vector3 to = transform.position - beam.position;
        float distance = to.magnitude;
        if (distance > Mathf.Min(torch.Beam.range * 0.85f, maxDistance) || distance < 0.01f) return false;
        if (Vector3.Angle(beam.forward, to) > torch.Beam.spotAngle * 0.35f) return false;
        foreach (RaycastHit hit in Physics.RaycastAll(beam.position, to, distance - 0.3f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (robot != null && hit.collider.transform.IsChildOf(robot)) continue;
            return false;
        }
        return true;
    }

    /// <summary>Set by the locker: fully charged (solved, or restored from a save), or emptied after a wrong order.</summary>
    public void SetCharged(bool charged, bool fizzle = false)
    {
        Charged = charged;
        Charge = charged ? 1f : 0f;
        if (fizzle) flicker = 1f;
        ShowLevel();
    }

    private void ShowLevel()
    {
        // A fizzle flickers the lamp hard as it dies.
        float level = Charge * Charge;
        if (flicker > 0f) level = Random.value < 0.5f ? flicker : 0f;
        float shown = Charged ? 1f : Mathf.Lerp(0.04f, 0.8f, level);
        if (lamp != null)
        {
            lamp.color = litColour;
            lamp.intensity = Mathf.Lerp(0f, 6f, shown);
            lamp.enabled = shown > 0.05f;
        }
        if (face != null)
        {
            face.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", litColour * Mathf.Lerp(0.02f, 4f, shown));
            face.SetPropertyBlock(block);
        }
    }
}
