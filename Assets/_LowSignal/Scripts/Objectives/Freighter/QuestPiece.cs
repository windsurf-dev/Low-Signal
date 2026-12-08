using UnityEngine;
using static HudStyle;

/// <summary>
/// The Sunken Freighter's quest item, the data entry, on the captain's deck: it turns slowly and glows. Hold F to recover
/// it, which is what the level exit waits for. Remembered in LevelProgress (as FreighterFlags.QuestPiece), and autosaved.
/// </summary>
public class QuestPiece : Interactable
{
    [SerializeField] private string itemName = "DATA ENTRY";
    [SerializeField] private string detail = "Recovered from the captain's deck. Now get out: BOOST through the cracked bridge window";
    [Tooltip("The glowing piece itself, hidden once recovered.")]
    [SerializeField] private GameObject visual;
    [SerializeField] private Light glow;
    [SerializeField] private float spin = 30f;

    private LevelProgress progress;

    public bool Recovered => Progress.Has(FreighterFlags.QuestPiece);
    public override string Prompt => "RECOVER " + itemName;
    public override float HoldSeconds => 1.2f;
    public override bool Available => !Recovered;

    private LevelProgress Progress => progress != null ? progress : progress = LevelProgress.For(this);

    private void Start()
    {
        Progress.Restored += Show;
        Show();
    }

    private void OnDestroy()
    {
        if (progress != null) progress.Restored -= Show;
    }

    private void Update()
    {
        if (visual != null && visual.activeSelf)
        {
            visual.transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
            if (glow != null) glow.intensity = 3f + Mathf.Sin(Time.time * 2.2f) * 0.8f;
        }
    }

    public override void Interact(UnderwaterSwimController robot)
    {
        if (Recovered) return;
        Progress.Set(FreighterFlags.QuestPiece);
        Show();
        HudToast.Show("RECOVERED", itemName, detail, Amber, 5f, null, SoundId.FragmentFound);
        if (SaveGameService.Instance != null && SaveGameService.Instance.SessionActive) SaveGameService.Instance.TrySave(out _);
    }

    private void Show()
    {
        bool recovered = Recovered;
        if (visual != null) visual.SetActive(!recovered);
        if (glow != null) glow.enabled = !recovered;
    }
}
