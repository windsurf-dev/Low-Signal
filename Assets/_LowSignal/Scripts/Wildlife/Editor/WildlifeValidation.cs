using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Batch check of the harmless wildlife, in play. Run Unity with -batchmode -projectPath &lt;project&gt;
/// -executeMethod WildlifeValidation.Run, without -nographics so it can render, and not on a project open in another
/// editor. It plays DeepReach, then the Shallows, then the city, directly (no new game, so the save file is never
/// written; the exits are shut so it never travels), and checks:
///  - every school swims about and stays in its home sphere, and scatters when the robot swims into it;
///  - the giant crabs walk about on the seabed (not floating or sunk in it) and scuttle off when the robot comes close;
///  - the whale swims round its loop, and the loop is still clear;
///  - the plastic bag jellies pulse, stay in their spheres and are pushed aside by the robot;
///  - nothing logs an error.
/// It saves a still of each to LOW_SIGNAL_PREVIEW_DIR (or Logs/WildlifePreviews) and exits 0 after WILDLIFE_CHECK_PASS, or 1.
/// </summary>
[InitializeOnLoad]
public static class WildlifeValidation
{
    const string Key = "LowSignal.WildlifeValidation";

    static IEnumerator routine;
    static bool finished;
    static readonly List<string> errors = new List<string>();
    static readonly Stack<IEnumerator> running = new Stack<IEnumerator>();
    static UnderwaterSwimController player;
    static AbilityWheel wheel;
    static Camera view;

    static WildlifeValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += Tick;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene(WildlifeBuilder.DeepReachScene);
        SessionState.SetBool(Key, true);
        SessionState.SetFloat(Key + ".Started", (float)EditorApplication.timeSinceStartup);
        EditorApplication.isPlaying = true;
    }

    static void Changed(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false) && routine == null) Begin();
    }

    static void Begin()
    {
        Application.logMessageReceived += Count;
        routine = Steps();
        running.Clear();
        running.Push(routine);
    }

    static bool Advance()
    {
        while (running.Count > 0)
        {
            IEnumerator top = running.Peek();
            if (top.MoveNext())
            {
                if (top.Current is IEnumerator nested)
                {
                    running.Push(nested);
                    continue;
                }
                return true;
            }
            running.Pop();
        }
        return false;
    }

    static void Tick()
    {
        if (finished || !SessionState.GetBool(Key, false)) return;
        if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + ".Started", 0f) > 600)
        {
            Fail(new Exception("The check didn't finish within ten minutes of starting"));
            return;
        }
        if (routine == null && EditorApplication.isPlaying && Time.frameCount > 5) Begin();
        if (routine == null || !EditorApplication.isPlaying) return;
        try
        {
            if (Advance()) return;
            finished = true;
            Debug.Log("WILDLIFE_CHECK_PASS");
            Exit(0);
        }
        catch (Exception e) { Fail(e); }
    }

    static IEnumerator Wait(float seconds)
    {
        float until = Time.time + seconds;
        while (Time.time < until) yield return null;
    }

    static IEnumerator Steps()
    {
        yield return Arrive("DeepReach");
        yield return CheckSchools(5);
        yield return CheckCrabs();
        yield return CheckWhale();

        SceneManager.LoadScene("Shallows");
        yield return null;
        yield return Arrive("Shallows");
        yield return CheckSchools(6);
        yield return CheckJellies();

        SceneManager.LoadScene("UnderwaterCity");
        yield return null;
        yield return Arrive("UnderwaterCity");
        yield return CheckSchools(5);

        Require(errors.Count == 0, "Errors were logged: " + string.Join(" | ", errors.Take(5)));
    }

    static IEnumerator Arrive(string scene)
    {
        float started = Time.time;
        while ((SceneManager.GetActiveScene().name != scene || SaveGameService.Instance == null || SaveGameService.Instance.IsLoading) && Time.time - started < 30f) yield return null;
        Require(SceneManager.GetActiveScene().name == scene, "Didn't arrive in " + scene);
        yield return Wait(1f);
        // Never write the real save: no session is running, and the exits (which would travel and save) are shut.
        Require(!SaveGameService.Instance.SessionActive, "A save session is running; this check mustn't touch the save file");
        foreach (var exit in UnityEngine.Object.FindObjectsByType<LevelExit>(FindObjectsSortMode.None))
            foreach (var collider in exit.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        Require(player != null, scene + " has no player");
        wheel = player.GetComponent<AbilityWheel>();
        view = player.GetComponentInChildren<Camera>();
        var group = GameObject.Find(WildlifeBuilder.GroupName);
        Require(group != null, scene + " has no '" + WildlifeBuilder.GroupName + "'");
        Debug.Log("WILDLIFE_CHECK: in " + scene);
    }

    static string Level => SceneManager.GetActiveScene().name;

    static IEnumerator CheckSchools(int least)
    {
        var schools = UnityEngine.Object.FindObjectsByType<FishSchool>(FindObjectsSortMode.InstanceID);
        Require(schools.Length >= least, Level + " has " + schools.Length + " fish schools, fewer than " + least);
        foreach (var each in schools) Require(each.Count > 0, each.name + " has no fish");
        var start = schools.Select(s => Enumerable.Range(0, s.Count).Select(i => s.Fish(i).position).ToArray()).ToArray();
        // Look from a little off so the schools far from the robot still run (they rest beyond the camera's reach).
        var school = schools.OrderBy(s => (s.Home - player.transform.position).sqrMagnitude).First();
        Teleport(school.Home + new Vector3(0f, -0.5f, -school.HomeRadius - 7f), school.Home);
        yield return Wait(3f);
        float moved = Enumerable.Range(0, school.Count).Average(i => (school.Fish(i).position - start[Array.IndexOf(schools, school)][i]).magnitude);
        Require(moved > 0.5f, school.name + " in " + Level + " hardly moved: " + moved.ToString("0.00") + " m on average in 3 s");
        foreach (var s in schools)
            for (int i = 0; i < s.Count; i++)
                Require((s.Fish(i).position - s.Home).magnitude <= s.HomeRadius + 0.01f, s.Fish(i).name + " of " + s.name + " left its home sphere");
        Capture(Level + " - school");

        // Swim into it: the fish scatter.
        Teleport(school.Home + Vector3.back * 0.8f, school.Home + Vector3.forward * 5f);
        yield return Wait(0.6f);
        Require(school.Alarm > 0.3f, school.name + " didn't scatter from the robot (alarm " + school.Alarm.ToString("0.00") + ")");
        yield return Wait(1.2f);
        Vector3 robot = player.transform.position;
        float nearest = Enumerable.Range(0, school.Count).Min(i => (school.Fish(i).position - robot).magnitude);
        Require(nearest > 0.9f, school.name + ": a fish stayed " + nearest.ToString("0.00") + " m from the robot instead of darting away");
        Capture(Level + " - school scattering");
        Debug.Log($"WILDLIFE_CHECK: {schools.Length} schools in {Level} swim, stay home and scatter (nearest fish {nearest:0.0} m from the robot)");
        Teleport(school.Home + new Vector3(0f, 0f, -school.HomeRadius - 25f), school.Home);
        yield return Wait(0.5f);
    }

    static IEnumerator CheckCrabs()
    {
        var crabs = UnityEngine.Object.FindObjectsByType<GiantCrab>(FindObjectsSortMode.InstanceID);
        Require(crabs.Length >= 4, "DeepReach has " + crabs.Length + " giant crabs");
        var start = crabs.Select(c => c.transform.position).ToArray();
        var crab = crabs.OrderBy(c => (c.transform.position - player.transform.position).sqrMagnitude).First();
        Teleport(crab.transform.position + new Vector3(0f, 2.5f, -9f), crab.transform.position + Vector3.up * 0.6f);
        yield return Wait(9f);
        int walked = Enumerable.Range(0, crabs.Length).Count(i => (crabs[i].transform.position - start[i]).magnitude > 0.3f);
        Require(walked >= 2, "Only " + walked + " giant crabs walked anywhere in 9 s");
        foreach (var c in crabs)
        {
            Require((c.transform.position - c.Home).magnitude <= c.HomeRadius + 2f, c.name + " wandered off, " + (c.transform.position - c.Home).magnitude.ToString("0.0") + " m from home");
            Require(Physics.Raycast(c.transform.position + Vector3.up * 2f, Vector3.down, out RaycastHit ground, 6f, ~0, QueryTriggerInteraction.Ignore)
                && Mathf.Abs(ground.point.y - c.transform.position.y) < 0.4f, c.name + " isn't standing on the seabed");
        }
        Capture("DeepReach - giant crab");

        Vector3 before = crab.transform.position;
        Teleport(crab.transform.position + new Vector3(0f, 1.2f, -2.2f), crab.transform.position);
        yield return Wait(0.5f);
        Require(crab.Scared, crab.name + " didn't notice the robot 2 m away");
        Capture("DeepReach - giant crab rearing");
        yield return Wait(2f);
        Require((crab.transform.position - player.transform.position).magnitude > (before - player.transform.position).magnitude + 0.5f,
            crab.name + " didn't scuttle away from the robot");
        Debug.Log($"WILDLIFE_CHECK: {crabs.Length} giant crabs walk the seabed ({walked} moved) and scuttle off from the robot");
    }

    static IEnumerator CheckWhale()
    {
        var whale = UnityEngine.Object.FindFirstObjectByType<PlasticWhale>();
        Require(whale != null, "DeepReach has no whale");
        Require(WildlifeBuilder.LoopClear(whale), "The whale's loop runs into something");
        Vector3 start = whale.transform.position;
        yield return Wait(4f);
        float moved = (whale.transform.position - start).magnitude;
        Require(moved > 6f, "The whale only swam " + moved.ToString("0.0") + " m in 4 s");
        float off = Mathf.Abs(new Vector2(whale.transform.position.x - whale.Centre.x, whale.transform.position.z - whale.Centre.z).magnitude - whale.Radius);
        Require(off < 0.5f, "The whale is " + off.ToString("0.0") + " m off its loop");
        Vector3 at = whale.transform.position, side = Vector3.Cross(Vector3.up, whale.transform.forward).normalized;
        Teleport(at - side * 26f + whale.transform.forward * 8f + Vector3.down * 6f, at);
        yield return Wait(0.2f);
        Capture("DeepReach - plastic whale");
        Debug.Log($"WILDLIFE_CHECK: the whale circles {whale.Radius:0} m round the wreck ({moved:0.0} m in 4 s), its loop clear");
    }

    static IEnumerator CheckJellies()
    {
        var jellies = UnityEngine.Object.FindObjectsByType<PlasticBagJelly>(FindObjectsSortMode.InstanceID);
        Require(jellies.Length >= 9, "The Shallows has " + jellies.Length + " plastic bag jellies");
        var jelly = jellies.OrderBy(j => (j.transform.position - player.transform.position).sqrMagnitude).First();
        Transform bag = jelly.transform.Find("Bag");
        Teleport(jelly.transform.position + new Vector3(0f, -0.3f, -4.5f), jelly.transform.position);
        float least = float.MaxValue, most = float.MinValue;
        for (float t = 0f; t < 4f; t += Time.deltaTime)
        {
            least = Mathf.Min(least, bag.localScale.x);
            most = Mathf.Max(most, bag.localScale.x);
            yield return null;
        }
        Require(most - least > 0.1f, jelly.name + " didn't pulse");
        foreach (var j in jellies)
            Require((j.transform.position - j.Home).magnitude <= j.HomeRadius, j.name + " drifted out of its home sphere");
        Capture("Shallows - plastic bag jelly");

        Vector3 before = jelly.transform.position;
        Teleport(jelly.transform.position + new Vector3(0f, -0.6f, -1.2f), jelly.transform.position + Vector3.forward * 3f);
        yield return Wait(2f);
        Require((jelly.transform.position - before).magnitude > 0.15f, jelly.name + " wasn't pushed aside by the robot");
        Debug.Log($"WILDLIFE_CHECK: {jellies.Length} plastic bag jellies pulse, drift, stay home and are pushed aside by the robot");
    }

    static void Teleport(Vector3 position, Vector3 lookAt)
    {
        PlayerSaveData state = player.CaptureSaveState();
        if (wheel != null) wheel.CaptureSaveState(state);
        Vector3 eye = position + Vector3.up * 1.2f;
        Vector3 toward = lookAt - eye;
        float yaw = Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Asin(Mathf.Clamp(toward.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        state.position = position;
        state.heading = yaw;
        state.look = new Vector2(Mathf.Clamp(pitch, -60f, 60f), yaw);
        player.RestoreSaveState(state);
    }

    static void Capture(string name)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || view == null) return;
        string folder = Environment.GetEnvironmentVariable("LOW_SIGNAL_PREVIEW_DIR");
        if (string.IsNullOrEmpty(folder)) folder = "Logs/WildlifePreviews";
        Directory.CreateDirectory(folder);
        var target = new RenderTexture(1280, 720, 24);
        RenderTexture previousTarget = view.targetTexture, previousActive = RenderTexture.active;
        view.targetTexture = target;
        view.Render();
        RenderTexture.active = target;
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        image.Apply();
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = previousActive;
        view.targetTexture = previousTarget;
        UnityEngine.Object.DestroyImmediate(image);
        target.Release();
        UnityEngine.Object.DestroyImmediate(target);
    }

    static void Count(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Fail(Exception e)
    {
        finished = true;
        Debug.LogException(e);
        Debug.Log("WILDLIFE_CHECK_FAIL: " + e.Message);
        Exit(1);
    }

    static void Exit(int code)
    {
        SessionState.EraseBool(Key);
        Application.logMessageReceived -= Count;
        EditorApplication.Exit(code);
    }
}
