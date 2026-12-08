using UnityEngine;
using static HudStyle;

/// <summary>
/// The way out of an area: swimming into this trigger travels to the next area (saving there on arrival), once the
/// area's goal is done (a LevelProgress flag, such as level 2's Artifact). Until then a notice says what's missing. With
/// an ExitCutscene beside it, that plays first and travels on at its end.
/// </summary>
[RequireComponent(typeof(Collider))]
public class LevelExit : MonoBehaviour
{
    [SerializeField] private string destinationScene = "UnderwaterCity";
    [Tooltip("LevelProgress flag needed before it lets the robot through; empty for none.")]
    [SerializeField] private string requiredFlag = "";
    [SerializeField] private string missingTitle = "NOT YET";
    [SerializeField] private string missingDetail = "";

    private bool leaving;
    private float nextNotice;

    public string Destination => destinationScene;

    private void Awake() => GetComponent<Collider>().isTrigger = true;

    private void OnTriggerEnter(Collider other) => TryLeave(other);
    private void OnTriggerStay(Collider other) => TryLeave(other);

    private void TryLeave(Collider other)
    {
        if (leaving || other.GetComponentInParent<UnderwaterSwimController>() == null) return;
        if (!string.IsNullOrEmpty(requiredFlag) && !LevelProgress.For(this).Has(requiredFlag))
        {
            if (Time.time < nextNotice) return;
            nextNotice = Time.time + 4f;
            HudToast.Show("OBJECTIVE", missingTitle, missingDetail, Amber, 3f, null, SoundId.UiDenied);
            return;
        }
        if (!Application.CanStreamedLevelBeLoaded(destinationScene))
        {
            Debug.LogError("Level exit destination is missing from Build Settings: " + destinationScene, this);
            return;
        }
        leaving = true;
        var cutscene = GetComponent<ExitCutscene>();
        if (cutscene != null) cutscene.Play(Travel);
        else Travel();
    }

    private bool Travel()
    {
        if (SaveGameService.Instance.TravelTo(destinationScene, out string error)) return true;
        leaving = false;
        Debug.LogError(error, this);
        return false;
    }
}
