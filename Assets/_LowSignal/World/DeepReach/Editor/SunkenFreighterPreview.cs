using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Level 2 preview stills: renders Deep Reach from fixed views with a temporary bright light so the layout can be
/// checked. Writes PNGs to LOW_SIGNAL_PREVIEW_DIR (or Previews/DeepReach) and logs where the key parts are.
/// </summary>
public static class SunkenFreighterPreview
{
    const string ScenePath = "Assets/_LowSignal/Scenes/DeepReach.unity";

    static string Folder()
    {
        string dir = Environment.GetEnvironmentVariable("LOW_SIGNAL_PREVIEW_DIR");
        if (string.IsNullOrEmpty(dir)) dir = "Previews/DeepReach";
        Directory.CreateDirectory(dir);
        return dir;
    }

    [MenuItem("Low Signal/Level 2/Capture layout previews")]
    public static void Capture()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath);
        Report(scene);
        string dir = Folder();
        var ambient = RenderSettings.ambientLight; var mode = RenderSettings.ambientMode; bool fog = RenderSettings.fog;
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.5f, .55f, .55f); RenderSettings.fog = false;
        var sunGo = new GameObject("Preview sun"); var sun = sunGo.AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f; sunGo.transform.rotation = Quaternion.Euler(60, 30, 0);
        var camGo = new GameObject("Preview camera"); var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.05f, .07f, .09f); cam.farClipPlane = 2000;
        try
        {
            Bounds all = new Bounds(Vector3.zero, Vector3.zero); bool any = false;
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>()))
            { if (!any) { all = r.bounds; any = true; } else all.Encapsulate(r.bounds); }
            Debug.Log("FREIGHTER_PREVIEW bounds of all renderers: " + all.min + " .. " + all.max);
            cam.orthographic = true;
            cam.orthographicSize = Mathf.Max(all.extents.x, all.extents.z) * 1.05f;
            Shot(cam, new Vector3(all.center.x, all.max.y + 50, all.center.z), Quaternion.Euler(90, 0, 0), dir + "/map-whole.png");
            var ship = scene.GetRootGameObjects().First(g => g.name.StartsWith("05 -")).transform;
            Bounds sb = ship.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            cam.orthographicSize = Mathf.Max(sb.extents.x, sb.extents.z) * 0.75f;
            Shot(cam, new Vector3(sb.center.x, sb.max.y + 30, sb.center.z), Quaternion.Euler(90, 0, 0), dir + "/map-ship.png");
            cam.orthographic = false; cam.fieldOfView = 55;
            Shot(cam, ship.TransformPoint(new Vector3(0, 40, -95)), Quaternion.LookRotation(ship.position + Vector3.up * 15 - ship.TransformPoint(new Vector3(0, 40, -95))), dir + "/ship-side.png");
            Shot(cam, ship.TransformPoint(new Vector3(-110, 35, 30)), Quaternion.LookRotation(ship.TransformPoint(new Vector3(-40, 15, 0)) - ship.TransformPoint(new Vector3(-110, 35, 30))), dir + "/ship-stern.png");
            var player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
            if (player != null)
            {
                var p = player.transform;
                Shot(cam, p.position + Vector3.up * 3 - p.forward * 6, Quaternion.LookRotation(p.forward), dir + "/spawn-view.png");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(camGo); UnityEngine.Object.DestroyImmediate(sunGo);
            RenderSettings.ambientLight = ambient; RenderSettings.ambientMode = mode; RenderSettings.fog = fog;
        }
    }

    public static void CaptureBatch()
    {
        try { Capture(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void Report(UnityEngine.SceneManagement.Scene scene)
    {
        var player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        if (player != null) Debug.Log("FREIGHTER_PREVIEW player at " + player.transform.position + " facing " + player.transform.forward);
        var ship = scene.GetRootGameObjects().First(g => g.name.StartsWith("05 -")).transform;
        Debug.Log("FREIGHTER_PREVIEW ship " + ship.position + " rot " + ship.eulerAngles + " scale " + ship.lossyScale);
        foreach (Transform t in ship.GetComponentsInChildren<Transform>().Where(t => t.parent == ship || (t.parent != null && t.parent.parent == ship && t.childCount > 0)))
            Debug.Log("FREIGHTER_PREVIEW part '" + t.name + "' local " + t.localPosition + " rot " + t.localEulerAngles + " children " + t.childCount);
        foreach (string name in new[] { "Lower house", "Upper house", "Wheelhouse", "Accommodation deck", "Funnel", "Foredeck" })
        {
            var t = ship.GetComponentsInChildren<Transform>().FirstOrDefault(x => x.name == name);
            if (t != null) Debug.Log("FREIGHTER_PREVIEW box '" + name + "' world bounds " + t.GetComponent<Renderer>().bounds.min + " .. " + t.GetComponent<Renderer>().bounds.max);
        }
        foreach (var root in scene.GetRootGameObjects())
            Debug.Log("FREIGHTER_PREVIEW root '" + root.name + "' children " + root.transform.childCount);
    }

    static void Shot(Camera cam, Vector3 pos, Quaternion rot, string path)
    {
        cam.transform.SetPositionAndRotation(pos, rot);
        var rt = RenderTexture.GetTemporary(1600, 1000, 24); var old = RenderTexture.active;
        cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
        var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        cam.targetTexture = null; RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); UnityEngine.Object.DestroyImmediate(tex);
    }
}
