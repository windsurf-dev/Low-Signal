using UnityEngine;
using static HudStyle;

/// <summary>
/// A checkpoint: a trigger volume with a beacon. The first time the robot swims into it, the beacon turns from amber
/// to cyan, CHECKPOINT shows, and the game saves (only in a game started from the title screen, so playing an area
/// straight from the editor never overwrites the save). SIGNAL LOST then returns the robot here, with the area's
/// progress as it was. Reached checkpoints are remembered in LevelProgress.
/// </summary>
[RequireComponent(typeof(Collider))]
public class Checkpoint : MonoBehaviour
{
    [Tooltip("Shown on the toast: CHECKPOINT 2 OF 3, for example.")]
    [SerializeField, Min(1)] private int number = 1;
    [SerializeField, Min(1)] private int count = 3;
    [SerializeField] private string place = "";
    [Tooltip("Lights that turn cyan once it's reached.")]
    [SerializeField] private Light[] beacons = new Light[0];
    [Tooltip("Renderers whose emission turns cyan once it's reached.")]
    [SerializeField] private Renderer[] glows = new Renderer[0];

    private LevelProgress progress;
    private MaterialPropertyBlock block;

    public string Flag => "checkpoint:" + number;
    public bool Reached => progress != null && progress.Has(Flag);

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        block = new MaterialPropertyBlock();
    }

    private void Start()
    {
        progress = LevelProgress.For(this);
        progress.Restored += Show;
        Show();
    }

    private void OnDestroy()
    {
        if (progress != null) progress.Restored -= Show;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (progress == null || Reached || other.GetComponentInParent<UnderwaterSwimController>() == null) return;
        Reach();
    }

    /// <summary>Marks it reached and saves; called when the robot swims in (and by tests).</summary>
    public void Reach()
    {
        if (progress == null) progress = LevelProgress.For(this);
        if (!progress.Set(Flag)) return;
        Show();
        // Played straight from the editor there's no game to save into.
        bool saved = SaveGameService.Instance.SessionActive && SaveGameService.Instance.TrySave(out _);
        HudToast.Show("CHECKPOINT " + number + " OF " + count, saved ? "PROGRESS SAVED" : "CHECKPOINT REACHED", place, Cyan, 2.5f, null, SoundId.Checkpoint);
    }

    private void Show()
    {
        Color colour = Reached ? Cyan : Amber;
        foreach (Light beacon in beacons) if (beacon != null) beacon.color = colour;
        foreach (Renderer glow in glows)
        {
            if (glow == null) continue;
            glow.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", colour * 3f);
            block.SetColor("_BaseColor", colour);
            glow.SetPropertyBlock(block);
        }
    }
}
