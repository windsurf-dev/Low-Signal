using System.Collections;
using UnityEngine;
using static HudStyle;

/// <summary>
/// The one cargo container in the freighter's hold that holds code fragment A. It looks like all the others; only the
/// SCANNER picks it up (its ScanTarget), and only once it has been scanned can it be opened (F): the doors swing open on
/// a glowing data tablet, and the fragment is read. Remembered in LevelProgress.
/// </summary>
[RequireComponent(typeof(ScanTarget))]
public class CargoContainer : Interactable
{
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;
    [Tooltip("Degrees each door swings open.")]
    [SerializeField] private float swing = 110f;
    [Tooltip("The glowing tablet inside, shown when the doors open.")]
    [SerializeField] private GameObject tablet;

    private ScanTarget scan;
    private LevelProgress progress;
    private Quaternion leftShut, rightShut;

    public bool IsOpen => Progress.Has(FreighterFlags.FragmentA);
    public bool Scanned => scan != null && scan.LastScanned > 0f;
    public override string Prompt => "OPEN CONTAINER";
    public override float HoldSeconds => 0.8f;
    public override bool Available => Scanned && !IsOpen;

    private LevelProgress Progress => progress != null ? progress : progress = LevelProgress.For(this);

    private void Awake()
    {
        scan = GetComponent<ScanTarget>();
        if (leftDoor != null) leftShut = leftDoor.localRotation;
        if (rightDoor != null) rightShut = rightDoor.localRotation;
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

    public override void Interact(UnderwaterSwimController robot)
    {
        if (IsOpen) return;
        Progress.Set(FreighterFlags.FragmentA);
        GameAudio.Play(SoundId.MetalClang, transform.position);
        GameAudio.Play(SoundId.DoorServo, transform.position, 0.7f, 0.8f);
        StartCoroutine(Swing(0.9f));
        if (tablet != null) tablet.SetActive(true);
        if (scan != null) scan.enabled = false;
        var objectives = FreighterObjectives.Current;
        string code = objectives != null ? Spaced(objectives.FragmentA) : "??";
        HudToast.Show("CODE FRAGMENT A", code, "The first half of the captain's door code", Amber, 5f, null, SoundId.FragmentFound);
    }

    public static string Spaced(string digits) => string.Join(" ", digits.ToCharArray());

    private void Show()
    {
        bool open = IsOpen;
        if (tablet != null) tablet.SetActive(open);
        if (scan != null) scan.enabled = !open;
        SetDoors(open ? 1f : 0f);
    }

    private IEnumerator Swing(float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            SetDoors(Mathf.SmoothStep(0f, 1f, t / seconds));
            yield return null;
        }
        SetDoors(1f);
    }

    private void SetDoors(float open)
    {
        if (leftDoor != null) leftDoor.localRotation = leftShut * Quaternion.Euler(0f, -swing * open, 0f);
        if (rightDoor != null) rightDoor.localRotation = rightShut * Quaternion.Euler(0f, swing * open, 0f);
    }
}
