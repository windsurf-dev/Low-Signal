using UnityEngine;
using static HudStyle;

/// <summary>
/// The engine room's access panel for the captain's door: press F to bring up the keypad (CodeKeypad) and type the
/// four-digit code made of fragments A and B. The right code unlocks the captain's door (LevelProgress) and turns the
/// panel's screen from red to cyan.
/// </summary>
public class CodePanel : Interactable
{
    [SerializeField] private Renderer screen;
    [SerializeField] private Light screenLight;

    private LevelProgress progress;
    private MaterialPropertyBlock block;

    public bool Unlocked => Progress.Has(FreighterFlags.DoorUnlocked);
    public override string Prompt => "USE ACCESS PANEL";
    public override bool Available => !Unlocked && !CodeKeypad.IsOpen;

    private LevelProgress Progress => progress != null ? progress : progress = LevelProgress.For(this);

    private void Awake() => block = new MaterialPropertyBlock();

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
        var objectives = FreighterObjectives.Current;
        if (objectives == null) return;
        GameAudio.PlayUI(SoundId.KeypadBeep);
        CodeKeypad.Open(robot, objectives, Submit);
    }

    /// <summary>Checks a code; the right one unlocks the captain's door. Used by the keypad (and by tests).</summary>
    public bool Submit(string code)
    {
        var objectives = FreighterObjectives.Current;
        if (objectives == null || code != objectives.Code) return false;
        Progress.Set(FreighterFlags.DoorUnlocked);
        Show();
        HudToast.Show("ACCESS GRANTED", "CAPTAIN'S DOOR UNLOCKED", "It's at the top of the vents. BOOST through the cracked hatch above", Cyan, 5f, null, SoundId.AccessGranted);
        return true;
    }

    private void Show()
    {
        Color colour = Unlocked ? Cyan : Red;
        if (screenLight != null) screenLight.color = colour;
        if (screen != null)
        {
            screen.GetPropertyBlock(block);
            block.SetColor("_EmissionColor", colour * 1.1f);
            block.SetColor("_BaseColor", colour * 0.3f);
            screen.SetPropertyBlock(block);
        }
    }
}
