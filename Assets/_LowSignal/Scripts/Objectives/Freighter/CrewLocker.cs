using System.Collections;
using UnityEngine;
using static HudStyle;

/// <summary>
/// The crew quarters' locker and its light-box lock. The three LightBoxes must be charged with the robot's LIGHT in
/// their order (1, 2, 3, given by the stripes painted beside them). Charging one out of turn rejects the sequence: all
/// three fizzle out and it starts again. The right order unlocks the locker, which swings open on code fragment B;
/// take it with F. The solved lock and the fragment are remembered in LevelProgress.
/// </summary>
public class CrewLocker : Interactable
{
    [SerializeField] private LightBox[] boxes = new LightBox[0];
    [SerializeField] private Transform door;
    [Tooltip("Degrees the door swings open.")]
    [SerializeField] private float swing = 105f;
    [Tooltip("The glowing card inside, until it's taken.")]
    [SerializeField] private GameObject card;
    [SerializeField] private Light statusLamp;

    private LevelProgress progress;
    private Quaternion shut;
    private int next = 1;

    public bool Solved => Progress.Has(FreighterFlags.BoxesSolved);
    public bool Taken => Progress.Has(FreighterFlags.FragmentB);
    /// <summary>The order number the lock expects next.</summary>
    public int Next => next;
    public LightBox[] Boxes => boxes;
    public override string Prompt => "TAKE CODE FRAGMENT B";
    public override bool Available => Solved && !Taken;

    private LevelProgress Progress => progress != null ? progress : progress = LevelProgress.For(this);

    private void Awake()
    {
        if (door != null) shut = door.localRotation;
        foreach (LightBox box in boxes) if (box != null) box.Attach(this);
    }

    private void Start()
    {
        Progress.Restored += Show;
        Show();
    }

    private void OnDestroy()
    {
        if (progress != null) progress.Restored -= Show;
    }

    /// <summary>A box has just been fully charged.</summary>
    public void OnCharged(LightBox box)
    {
        if (Solved) return;
        if (box.Order == next)
        {
            next++;
            GameAudio.Play(SoundId.LightBoxDone, box.transform.position);
            if (next <= boxes.Length) return;
            Progress.Set(FreighterFlags.BoxesSolved);
            GameAudio.Play(SoundId.DoorServo, transform.position);
            GameAudio.Play(SoundId.MetalClang, transform.position, 0.6f);
            StartCoroutine(Swing(1.1f));
            if (card != null) card.SetActive(true);
            SetLamp();
            HudToast.Show("CREW QUARTERS", "LOCKER UNLOCKED", "Take code fragment B", Cyan, 3.5f, null, SoundId.AccessGranted);
            return;
        }
        // Out of turn: everything fizzles out and the sequence starts again.
        next = 1;
        foreach (LightBox b in boxes) if (b != null) b.SetCharged(false, true);
        GameAudio.Play(SoundId.PuzzleReset, box.transform.position);
        HudToast.Show("LIGHT BOX LOCK", "SEQUENCE REJECTED", "The crew marked the order beside each box", Red, 3.5f, null, SoundId.AccessDenied);
    }

    public override void Interact(UnderwaterSwimController robot)
    {
        if (!Available) return;
        Progress.Set(FreighterFlags.FragmentB);
        if (card != null) card.SetActive(false);
        var objectives = FreighterObjectives.Current;
        string code = objectives != null ? CargoContainer.Spaced(objectives.FragmentB) : "??";
        HudToast.Show("CODE FRAGMENT B", code, "The second half of the captain's door code", Amber, 5f, null, SoundId.FragmentFound);
    }

    private void Show()
    {
        bool solved = Solved;
        next = solved ? boxes.Length + 1 : 1;
        foreach (LightBox box in boxes) if (box != null) box.SetCharged(solved);
        if (door != null) door.localRotation = shut * Quaternion.Euler(0f, solved ? -swing : 0f, 0f);
        if (card != null) card.SetActive(solved && !Taken);
        SetLamp();
    }

    private void SetLamp()
    {
        if (statusLamp != null) statusLamp.color = Solved ? Cyan : Red;
    }

    private IEnumerator Swing(float seconds)
    {
        for (float t = 0f; t < seconds && door != null; t += Time.deltaTime)
        {
            door.localRotation = shut * Quaternion.Euler(0f, -swing * Mathf.SmoothStep(0f, 1f, t / seconds), 0f);
            yield return null;
        }
        if (door != null) door.localRotation = shut * Quaternion.Euler(0f, -swing, 0f);
    }
}
