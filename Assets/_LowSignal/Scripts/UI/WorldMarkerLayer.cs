using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static HudStyle;

/// <summary>
/// HUD markers over things in the world, shown through walls: a coloured rhombus with an optional label and the
/// distance, which slides to the edge of the screen with an arrow when its target is off-screen or behind the camera.
/// Scattered fish (RoamingFish, in red) and scanner signals (ScanTarget, in amber) use it; call WorldMarkerLayer.Mark
/// from anywhere. A faint marker (MarkFaint: a signal the scanner only just caught, beyond its range) is smaller,
/// barely visible and flickers, with no label or distance. It
/// builds its own canvas in the active scene on first use, and hides while paused, in cutscenes, or once the robot
/// has lost power.
/// </summary>
public class WorldMarkerLayer : MonoBehaviour
{
    private const float MarkerSize = 24f;
    private const float EdgeMargin = 48f;

    private sealed class Marker
    {
        public Transform Target;
        public Vector3 Offset;
        public float Started, Seconds;
        public RectTransform Root, Diamond, Arrow;
        public CanvasGroup Group;
        public Text Distance, Label;
        public bool Faint;
    }

    private static WorldMarkerLayer current;

    private readonly List<Marker> markers = new List<Marker>();
    private RectTransform area;
    private CanvasGroup layerGroup;
    private Font font;
    private Sprite glow, glass, ring, core, arrow;
    private UnderwaterSwimController player;
    private Camera view;
    private PowerFailure power;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => current = null;

    /// <summary>
    /// Marks the target for the given seconds; marking a target that is already marked restarts it. The offset is in
    /// world space from the target's position. The label, if any, shows above the rhombus.
    /// </summary>
    public static void Mark(Transform target, Vector3 offset, Color color, float seconds, string label = null)
    {
        if (target == null) return;
        if (current == null) current = Build();
        current.Add(target, offset, color, seconds, label, false);
    }

    /// <summary>
    /// A faint marker: as Mark, but smaller, barely visible and flickering, with no label or distance, for something sensed
    /// at the edge of detection. It never downgrades a full marker already showing; marking the target properly later
    /// turns it into a full one.
    /// </summary>
    public static void MarkFaint(Transform target, Vector3 offset, Color color, float seconds, string label = null)
    {
        if (target == null) return;
        if (current == null) current = Build();
        if (current.markers.Exists(m => m.Target == target && !m.Faint)) return;
        current.Add(target, offset, color, seconds, label, true);
    }

    /// <summary>Removes the target's marker, if it has one.</summary>
    public static void Clear(Transform target)
    {
        if (current == null) return;
        for (int i = current.markers.Count - 1; i >= 0; i--)
            if (current.markers[i].Target == target) current.Remove(i);
    }

    /// <summary>Whether the target has a marker showing.</summary>
    public static bool IsMarked(Transform target) => current != null && current.markers.Exists(m => m.Target == target);

    /// <summary>Whether the target's marker is only a faint hint.</summary>
    public static bool IsFaint(Transform target) => current != null && current.markers.Exists(m => m.Target == target && m.Faint);

    private static WorldMarkerLayer Build()
    {
        GameObject canvas = CreateCanvas("World Markers", new Vector2(1280f, 720f), 9);
        var layer = canvas.AddComponent<WorldMarkerLayer>();
        layer.area = (RectTransform)canvas.transform;
        layer.layerGroup = canvas.AddComponent<CanvasGroup>();
        layer.layerGroup.blocksRaycasts = false;
        layer.font = LoadFont("Michroma-Regular", layer);
        // Drawn at twice the marker size so they stay crisp when the canvas scales up.
        int texture = Mathf.RoundToInt(MarkerSize * 2f);
        layer.glow = DiamondGlowSprite(texture, 12, 4f);
        layer.glass = DiamondSprite(texture, 0f, 4f);
        layer.ring = DiamondSprite(texture, 3f, 4f);
        layer.core = DiamondSprite(Mathf.RoundToInt(texture * 0.3f), 0f, 2f);
        layer.arrow = ChevronSprite(36, true);
        return layer;
    }

    private void Add(Transform target, Vector3 offset, Color color, float seconds, string label, bool faint)
    {
        Marker marker = markers.Find(m => m.Target == target);
        if (marker == null)
        {
            marker = Create(target, color, label);
            markers.Add(marker);
        }
        marker.Faint = faint;
        if (marker.Label != null && !string.IsNullOrEmpty(label) && marker.Label.text != label) marker.Label.text = label;
        marker.Offset = offset;
        marker.Seconds = Mathf.Max(0.5f, seconds);
        marker.Started = Time.time;
    }

    private Marker Create(Transform target, Color color, string label)
    {
        var marker = new Marker { Target = target };
        marker.Root = CreateRect("Marker " + target.name, area);
        marker.Root.anchorMin = marker.Root.anchorMax = Vector2.zero;
        marker.Root.pivot = new Vector2(0.5f, 0.5f);
        marker.Root.sizeDelta = Vector2.one * MarkerSize;
        marker.Group = marker.Root.gameObject.AddComponent<CanvasGroup>();
        marker.Group.alpha = 0f;
        marker.Diamond = Stretch(CreateRect("Rhombus", marker.Root));
        AddImage(Stretch(CreateRect("Glow", marker.Diamond), 6f), glow).color = WithAlpha(color, 0.45f);
        AddImage(Stretch(CreateRect("Glass", marker.Diamond)), glass).color = WithAlpha(Ink, 0.55f);
        AddImage(Stretch(CreateRect("Outline", marker.Diamond)), ring).color = color;
        AddImage(Stretch(CreateRect("Core", marker.Diamond), -MarkerSize * 0.35f), core).color = Ice;
        marker.Arrow = CreateRect("Arrow", marker.Root);
        marker.Arrow.sizeDelta = Vector2.one * 12f;
        AddImage(marker.Arrow, arrow).color = color;
        if (!string.IsNullOrEmpty(label))
        {
            RectTransform name = CreateRect("Label", marker.Root);
            name.anchorMin = name.anchorMax = new Vector2(0.5f, 1f);
            name.pivot = new Vector2(0.5f, 0f);
            name.anchoredPosition = new Vector2(0f, 6f);
            name.sizeDelta = new Vector2(120f, 14f);
            marker.Label = AddText(name, font, 9, label, color, TextAnchor.MiddleCenter);
        }
        RectTransform distance = CreateRect("Distance", marker.Root);
        distance.anchorMin = distance.anchorMax = new Vector2(0.5f, 0f);
        distance.pivot = new Vector2(0.5f, 1f);
        distance.anchoredPosition = new Vector2(0f, -6f);
        distance.sizeDelta = new Vector2(80f, 16f);
        marker.Distance = AddText(distance, font, 11, "", Ice, TextAnchor.MiddleCenter);
        return marker;
    }

    private void Remove(int index)
    {
        if (markers[index].Root != null) Destroy(markers[index].Root.gameObject);
        markers.RemoveAt(index);
    }

    private void LateUpdate()
    {
        if (player == null)
        {
            player = FindFirstObjectByType<UnderwaterSwimController>();
            if (player != null)
            {
                view = player.GetComponentInChildren<Camera>();
                power = player.GetComponent<PowerFailure>();
            }
        }
        if (view == null || !view.isActiveAndEnabled) view = Camera.main;
        bool hidden = view == null || SaveGameService.IsPaused || GuardianIntroCutscene.IsPlaying || ShallowsCrashIntro.IsPlaying
            || (power != null && power.IsDead);
        layerGroup.alpha = hidden ? 0f : 1f;
        Vector2 size = area.rect.size;
        Vector3 from = player != null ? player.transform.position : view != null ? view.transform.position : Vector3.zero;
        for (int i = markers.Count - 1; i >= 0; i--)
        {
            Marker marker = markers[i];
            float age = Time.time - marker.Started;
            if (marker.Target == null || !marker.Target.gameObject.activeInHierarchy || age > marker.Seconds)
            {
                Remove(i);
                continue;
            }
            if (view != null) Place(marker, age, size, from);
        }
    }

    private void Place(Marker marker, float age, Vector2 size, Vector3 from)
    {
        Vector3 world = marker.Target.position + marker.Offset;
        Vector3 viewport = view.WorldToViewportPoint(world);
        bool behind = viewport.z < 0f;
        // Behind the camera the projection is mirrored, so flip it to point the right way round.
        Vector2 point = behind ? Vector2.one - (Vector2)viewport : (Vector2)viewport;
        Vector2 position = Vector2.Scale(point, size);
        Vector2 centre = size * 0.5f;
        Vector2 half = Vector2.Max(centre - Vector2.one * EdgeMargin, Vector2.one);
        Vector2 offset = position - centre;
        bool offScreen = behind || Mathf.Abs(offset.x) > half.x || Mathf.Abs(offset.y) > half.y;
        if (offScreen)
        {
            if (offset.sqrMagnitude < 1f) offset = Vector2.down;
            // Slide out along the same direction until it meets the inset screen edge.
            float scale = Mathf.Min(half.x / Mathf.Max(Mathf.Abs(offset.x), 0.001f), half.y / Mathf.Max(Mathf.Abs(offset.y), 0.001f));
            position = centre + offset * scale;
        }
        marker.Root.anchoredPosition = position;
        marker.Arrow.gameObject.SetActive(offScreen);
        if (offScreen)
        {
            Vector2 direction = offset.normalized;
            marker.Arrow.anchoredPosition = direction * (MarkerSize * 0.5f + 10f);
            marker.Arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
        }
        float metres = Vector3.Distance(from, world);
        // A faint signal is only a glimmer: no distance and no name.
        string distance = marker.Faint ? "" : Mathf.RoundToInt(metres) + " M";
        if (marker.Distance.text != distance) marker.Distance.text = distance;
        if (marker.Label != null && marker.Label.enabled == marker.Faint) marker.Label.enabled = !marker.Faint;
        // Pops in, then fades over its last second.
        float appear = SmoothStep01(Mathf.Clamp01(age / 0.3f));
        float shrink = marker.Faint ? 0.7f : 1f;
        marker.Diamond.localScale = Vector3.one * Mathf.Lerp(1.8f, 1f, appear) * shrink;
        // Faint: very dim, and flickering like a signal at the edge of hearing.
        float faint = marker.Faint ? 0.08f + 0.03f * Mathf.Sin(Time.time * 7.3f + marker.Root.GetInstanceID()) * Mathf.Sin(Time.time * 2.9f) : 1f;
        marker.Group.alpha = appear * Mathf.Clamp01(marker.Seconds - age) * faint;
    }

    private void OnDestroy()
    {
        if (current == this) current = null;
    }
}
