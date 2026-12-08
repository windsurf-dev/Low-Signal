using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// A black screen between areas. ToBlack fades the screen out (ExitCutscene does, before travelling on); it stays black
/// while the next area loads, and once that area is ready (SaveGameService has placed and restored the robot) it fades
/// back in by itself and goes. It lives across the scene load and draws over the HUD but under the pause menu. It runs
/// on real time, held while the game is paused.
/// </summary>
public class ScreenFade : MonoBehaviour
{
    private const int SortingOrder = 90;
    // Frames to wait once the new area is ready, so the first thing seen is the settled area.
    private const int SettleFrames = 3;

    private static ScreenFade current;

    private CanvasGroup group;
    private float alpha, target, speed, clearSeconds = 1.5f;
    private bool loaded;
    private int settled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;

    /// <summary>How black the screen is: 0 clear, 1 black.</summary>
    public static float Alpha => current != null ? current.alpha : 0f;
    /// <summary>True while the fade is up at all: going out, black, or coming back in.</summary>
    public static bool Showing => current != null;

    /// <summary>
    /// Fades the screen to black over the seconds given. After the next area has loaded, it fades back in over
    /// clearSeconds.
    /// </summary>
    public static void ToBlack(float seconds, float clearSeconds = 1.5f)
    {
        if (current == null)
        {
            var host = new GameObject("Screen Fade");
            DontDestroyOnLoad(host);
            current = host.AddComponent<ScreenFade>();
        }
        current.target = 1f;
        current.speed = Rate(seconds);
        current.clearSeconds = clearSeconds;
    }

    /// <summary>Fades back in now, over the seconds given (when the travel it was for didn't happen, say).</summary>
    public static void Clear(float seconds)
    {
        if (current == null) return;
        current.target = 0f;
        current.speed = Rate(seconds);
    }

    private static float Rate(float seconds) => seconds > 0.001f ? 1f / seconds : 1000f;

    private void Awake()
    {
        GameObject canvas = CreateCanvas("Screen Fade Canvas", new Vector2(1280f, 720f), SortingOrder);
        canvas.transform.SetParent(transform, false);
        RectTransform black = Stretch(CreateRect("Black", canvas.transform));
        Image image = AddImage(black, null);
        image.color = Color.black;
        image.raycastTarget = false;
        group = canvas.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        group.interactable = false;
        SceneManager.sceneLoaded += Loaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= Loaded;
        if (current == this) current = null;
    }

    private void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        loaded = true;
        settled = 0;
    }

    private void Update()
    {
        bool loading = SaveGameService.Instance != null && SaveGameService.Instance.IsLoading;
        if (loaded && !loading && ++settled >= SettleFrames)
        {
            loaded = false;
            target = 0f;
            speed = Rate(clearSeconds);
        }
        if (!SaveGameService.IsPaused) alpha = Mathf.MoveTowards(alpha, target, speed * Time.unscaledDeltaTime);
        group.alpha = alpha;
        if (target <= 0f && alpha <= 0f) Destroy(gameObject);
    }
}
