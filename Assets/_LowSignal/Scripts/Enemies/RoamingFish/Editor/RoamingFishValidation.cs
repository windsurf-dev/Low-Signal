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
/// Batch check of the UnderwaterCity's roaming fish, camouflage, sonar and blueprint caches. Run Unity with
/// -batchmode -projectPath &lt;project&gt; -executeMethod RoamingFishValidation.Run, without -nographics so it can
/// render, and not on a project open in another editor. It plays the city directly (no new game, so the save file is
/// never written) and drives the robot by moving it and using its abilities from code:
/// CAMO unlocks on arrival; the fish patrol and keep out of walls; a fish spots the robot, chases, bites (energy lost,
/// robot knocked away) and gives up once it is gone; camouflage hides the robot from a fish, the light breaks it and a
/// bump gives it away; a sonar ping drops the cloak, reveals a cache in range (not one out of range) and brings a fish
/// to look; a cache downloads and saves; and a bite on a flat battery ends in SIGNAL LOST. It saves a still of each step
/// to LOW_SIGNAL_PREVIEW_DIR (or Logs/RoamingFishPreviews) and exits 0 after logging ROAMING_FISH_PASS, or 1.
/// </summary>
[InitializeOnLoad]
public static class RoamingFishValidation
{
    const string Key = "LowSignal.RoamingFishValidation";
    const string ScenePath = "Assets/_LowSignal/Scenes/UnderwaterCity.unity";

    static IEnumerator routine;
    static bool finished;
    static readonly List<string> errors = new List<string>();
    static UnderwaterSwimController player;
    static Rigidbody body;
    static AbilityWheel wheel;
    static PlayerEnergy energy;
    static Camouflage camo;
    static Flashlight flashlight;
    static SonarBlast sonar;
    static PowerFailure power;
    static BlueprintTracker tracker;
    static Camera view;

    static RoamingFishValidation()
    {
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.update += Tick;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene(ScenePath);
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

    // The steps wait on helpers (Wait, Until) by yielding them; run those to the end before resuming.
    static readonly Stack<IEnumerator> running = new Stack<IEnumerator>();

    /// <summary>Advances the steps by a frame; false once they have all finished.</summary>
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
        // Normally started on entering Play mode; this catches a run where that event didn't arrive.
        if (routine == null && EditorApplication.isPlaying && Time.frameCount > 5) Begin();
        if (routine == null || !EditorApplication.isPlaying) return;
        try
        {
            if (Advance()) return;
            finished = true;
            Debug.Log("ROAMING_FISH_PASS");
            Exit(0);
        }
        catch (Exception e) { Fail(e); }
    }

    static IEnumerator Wait(float seconds)
    {
        float until = Time.time + seconds;
        while (Time.time < until) yield return null;
    }

    /// <summary>Waits until the condition holds, failing with the message if it takes longer than the timeout.</summary>
    static IEnumerator Until(Func<bool> condition, float timeout, string message)
    {
        float until = Time.time + timeout;
        while (!condition())
        {
            Require(Time.time < until, message);
            yield return null;
        }
    }

    static IEnumerator Steps()
    {
        float loaded = Time.time;
        while (SaveGameService.Instance.IsLoading || Time.time - loaded < 1f) yield return null;
        Scene scene = SceneManager.GetActiveScene();
        player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        Require(player != null, "The city has no player");
        body = player.GetComponent<Rigidbody>();
        wheel = player.GetComponent<AbilityWheel>();
        energy = player.GetComponent<PlayerEnergy>();
        camo = player.GetComponent<Camouflage>();
        flashlight = player.GetComponent<Flashlight>();
        sonar = player.GetComponent<SonarBlast>();
        power = player.GetComponent<PowerFailure>();
        view = player.GetComponentInChildren<Camera>();
        tracker = UnityEngine.Object.FindFirstObjectByType<BlueprintTracker>();
        Require(camo != null, "The player has no Camouflage");
        Require(power != null, "The city's player has no PowerFailure");
        Require(tracker != null, "The city has no BlueprintTracker");

        // Arrival: CAMO unlocks with a toast.
        var unlocker = UnityEngine.Object.FindFirstObjectByType<AbilityUnlockOnArrival>();
        Require(wheel.IsUnlocked(AbilityId.Camo), "CAMO wasn't unlocked on arriving in the city (unlocker "
            + (unlocker == null ? "missing" : unlocker.isActiveAndEnabled ? "enabled" : "disabled")
            + ", area finished loading: " + (player.GetComponent<GameplaySaveMenu>() != null) + ")");
        Require(HudToast.Showing == "CAMO", "No NEW ABILITY toast for CAMO; showing: " + HudToast.Showing);
        List<RoamingFish> fish = RoamingFish.All.ToList();
        Require(fish.Count == 5, fish.Count + " roaming fish, not 5");
        Require(tracker.Total == 5 && tracker.Collected == 0, $"The tracker counts {tracker.Collected} / {tracker.Total} blueprints, not 0 / 5");
        List<BlueprintCache> caches = BlueprintCache.All.ToList();
        yield return Wait(0.5f);
        Capture("01 arrival - camo unlocked");

        // Patrol: every fish swims its route without ending up inside anything.
        Vector3[] starts = fish.Select(f => f.transform.position).ToArray();
        float patrolUntil = Time.time + 5f;
        while (Time.time < patrolUntil)
        {
            foreach (RoamingFish f in fish)
                Require(!Inside(f.transform.position, 0.3f), f.name + " is inside something at " + f.transform.position);
            yield return null;
        }
        for (int i = 0; i < fish.Count; i++)
        {
            float moved = Vector3.Distance(starts[i], fish[i].transform.position);
            Debug.Log($"FISH_PATROL: {fish[i].name} moved {moved:0.0} m to {fish[i].transform.position}, {fish[i].State}");
            Require(moved > 8f, fish[i].name + " only moved " + moved.ToString("0.0") + " m in 5 s of patrol");
            Require(fish[i].State == RoamingFish.Mood.Patrol, fish[i].name + " is " + fish[i].State + " on patrol");
        }

        // Sight: in plain view ahead of the south avenue fish, it notices, then chases.
        RoamingFish south = fish.First(f => f.name.Contains("South"));
        float seenFrom = Time.time;
        Teleport(InFront(south, 15f, 0f), south.transform.position);
        yield return Until(() => south.IsSuspicious || south.IsHunting, 4f, "The south fish didn't notice the robot 15 m ahead of it");
        Capture("02 noticed - suspicious");
        yield return Until(() => south.IsHunting, 6f, "The south fish noticed the robot but didn't chase it");
        Debug.Log($"FISH_SIGHT: chasing {Time.time - seenFrom:0.00} s after the robot appeared 15 m ahead");
        Require(FishThreatHUD.Showing != null && FishThreatHUD.Showing.StartsWith("HUNTED"), "The threat tag doesn't say HUNTED: " + FishThreatHUD.Showing);
        Capture("03 hunted");

        // Bite: keeping still, it lunges and bites: energy lost, robot knocked away.
        float before = energy.CurrentEnergy, knocked = 0f;
        Action<RoamingFish, float> onBite = (f, taken) => knocked = body.linearVelocity.magnitude;
        RoamingFish.Bit += onBite;
        yield return Until(() => south.Bites > 0, 10f, "The chasing fish never bit the robot");
        RoamingFish.Bit -= onBite;
        Debug.Log($"FISH_BITE: energy {before:0} -> {energy.CurrentEnergy:0}, knocked away at {knocked:0.0} m/s");
        Require(before - energy.CurrentEnergy >= 25f, "A bite only took " + (before - energy.CurrentEnergy).ToString("0") + " energy");
        Require(knocked >= 8f, "A bite only knocked the robot away at " + knocked.ToString("0.0") + " m/s");
        yield return Wait(0.15f);
        Capture("04 bitten");

        // Escape: once the robot is out of sight it searches, then goes back to patrolling.
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        yield return Until(() => !south.IsHunting, 6f, "The south fish kept hunting a robot it couldn't see");
        yield return Until(() => south.State == RoamingFish.Mood.Return || south.State == RoamingFish.Mood.Patrol, 12f,
            "The south fish never gave up its search");

        // Camouflage: cloaked beside the east avenue fish's path, it isn't noticed.
        energy.RestoreSavedEnergy(energy.MaxEnergy);
        RoamingFish east = fish.First(f => f.name.Contains("East"));
        Require(camo.Use() && camo.IsOn, "CAMO didn't switch on");
        yield return Wait(0.6f);
        Require(camo.IsHidden, "CAMO was on but not hiding the robot");
        Teleport(InFront(east, 12f, 5f), east.transform.position);
        float watchedFrom = Time.time;
        while (Time.time - watchedFrom < 3f)
        {
            Require(!east.IsHunting && !east.IsSuspicious, "The east fish noticed the camouflaged robot");
            yield return null;
        }
        Capture("05 camouflaged beside a fish");
        Require(flashlight.Use() && flashlight.IsOn, "The light didn't switch on");
        yield return Until(() => !camo.IsOn, 0.5f, "Switching the light on didn't drop the cloak");
        Require(camo.LastBreak == "LIGHT", "The cloak dropped for " + camo.LastBreak + " rather than the LIGHT");
        flashlight.SetOn(false);

        // A camouflaged robot right in a fish's way gets bumped, and found.
        Require(camo.Use(), "CAMO didn't switch back on");
        yield return Wait(0.6f);
        Teleport(east.Head + east.transform.forward * 1.2f, east.transform.position);
        yield return Until(() => east.IsHunting, 2f, "Bumping into the east fish while camouflaged didn't give the robot away");
        camo.SetOn(false);
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        energy.RestoreSavedEnergy(energy.MaxEnergy);
        yield return Wait(4f);

        // Sonar: from the street outside the corner shop, a ping drops the cloak and finds the cache inside.
        BlueprintCache shop = caches.First(c => c.name.Contains("corner shop"));
        BlueprintCache roof = caches.First(c => c.name.Contains("roof"));
        Require(camo.Use(), "CAMO didn't switch on for the sonar check");
        Vector3 street = new Vector3(-48f, 1.6f, -52f);
        Teleport(street, shop.Centre);
        yield return Wait(0.6f);
        Require(sonar.Use(), "SONAR BLAST didn't ping");
        Require(!camo.IsOn && camo.LastBreak == "SONAR", "Pinging the sonar didn't drop the cloak");
        float travel = Vector3.Distance(street, shop.transform.position) / 60f;
        Require(!shop.IsRevealed, "The cache was revealed before the ping reached it");
        yield return Wait(travel + 0.3f);
        Require(shop.IsRevealed && WorldMarkerLayer.IsMarked(shop.transform), "The ping didn't reveal and mark the corner shop's cache");
        Require(Vector3.Distance(street, roof.transform.position) > 70f && !roof.IsRevealed, "A cache out of the ping's range was revealed");
        yield return Wait(0.6f);
        Capture("06 sonar finds a cache");

        // Hearing: a ping near the plaza fish brings it to look.
        RoamingFish plaza = fish.First(f => f.name.Contains("plaza"));
        Vector3 behind = plaza.transform.position - plaza.transform.forward * 18f;
        behind.y = Mathf.Max(3f, behind.y - 6f);
        Teleport(behind, plaza.transform.position);
        yield return Wait(1.6f);
        Require(Vector3.Distance(player.transform.position, plaza.transform.position) <= plaza.HearingRange, "The plaza fish swam out of earshot");
        Require(sonar.Use(), "SONAR BLAST didn't ping near the plaza fish");
        yield return Wait(0.2f);
        Require(plaza.State == RoamingFish.Mood.Investigate || plaza.IsHunting, "The plaza fish didn't come to look at a ping it heard; it is " + plaza.State);
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        yield return Wait(1f);

        // Downloading: beside the cache, the prompt is up; the download counts and is saved.
        Vector3 front = shop.Centre - shop.transform.forward * 1.8f + Vector3.up * 0.4f;
        Teleport(front, shop.Centre);
        yield return Wait(0.4f);
        Require(tracker.Nearest() == shop, "The tracker doesn't offer the corner shop's cache from beside it ("
            + Vector3.Distance(player.GetComponent<Collider>().bounds.center, shop.Centre).ToString("0.0") + " m away)");
        Capture("07 download prompt");
        shop.CompleteDownload();
        yield return Wait(0.3f);
        Require(shop.IsDownloaded && tracker.Collected == 1, $"The download didn't count: {tracker.Collected} / {tracker.Total}");
        Require(HudToast.Showing == "BLUEPRINT ACQUIRED", "No BLUEPRINT ACQUIRED toast; showing: " + HudToast.Showing);
        Capture("08 blueprint acquired");
        var saved = new List<string>();
        BlueprintCache.CaptureDownloaded(scene, saved);
        Require(saved.Count == 1 && saved[0] == SaveIdentity.For(shop), "The save didn't record the downloaded cache");
        BlueprintCache.RestoreDownloaded(scene, new List<string>());
        Require(!shop.IsDownloaded, "Restoring a save without the cache left it downloaded");
        BlueprintCache.RestoreDownloaded(scene, saved);
        Require(shop.IsDownloaded, "Restoring the save didn't mark the cache downloaded");

        // The plaza fish from above, for a look at the model swimming.
        Teleport(plaza.transform.position + new Vector3(0f, 10f, -14f), plaza.transform.position);
        yield return Wait(0.5f);
        Capture("09 plaza fish");
        // Close up, to check the model and its swim: side on (head to the right) and from above (head to the top). The
        // fish is held level, its brain off, while its tail keeps beating.
        yield return Until(() => HudToast.Showing == null, 6f, "The toast didn't clear");
        Transform model = plaza.transform;
        plaza.enabled = false;
        model.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(model.forward, Vector3.up));
        yield return Wait(0.2f);
        CaptureFrom("11 fish side on", model.position + model.right * 8f, model.position);
        yield return Wait(0.3f);
        CaptureFrom("12 fish from above", model.position + Vector3.up * 8f - model.forward * 0.5f, model.position);
        plaza.enabled = true;

        // Death: a bite that empties the battery ends in SIGNAL LOST (the check stops before the checkpoint reloads).
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        yield return Wait(3f);
        RoamingFish hunter = fish.Where(f => !f.IsHunting).OrderBy(f => f.name.Contains("South") ? 0 : 1).First();
        Teleport(InFront(hunter, 10f, 0f), hunter.transform.position);
        energy.RestoreSavedEnergy(20f);
        int bites = hunter.Bites;
        yield return Until(() => hunter.Bites > bites, 14f, hunter.name + " never bit the robot on a nearly flat battery");
        yield return Until(() => power.IsDead, 1f, "Losing the last energy to a bite didn't end in SIGNAL LOST");
        yield return Wait(1.3f);
        Capture("10 signal lost");

        // The glowing materials keep their emission (without the keyword the eyes and screens render black).
        foreach (Renderer part in plaza.GetComponentsInChildren<Renderer>())
            if (part.name.StartsWith("Eye"))
                Require(part.sharedMaterial.IsKeywordEnabled("_EMISSION"), "The fish's eyes lost their emission");
        foreach (Renderer part in shop.GetComponentsInChildren<Renderer>())
            if (part.name == "Screen")
                Require(part.sharedMaterial.IsKeywordEnabled("_EMISSION"), "The cache screen lost its emission");

        Require(errors.Count == 0, errors.Count + " errors were logged. First: " + (errors.Count > 0 ? errors[0] : ""));
    }

    /// <summary>A clear spot ahead of a fish (and to one side), roughly at its height.</summary>
    static Vector3 InFront(RoamingFish fish, float ahead, float aside)
    {
        Vector3 forward = fish.transform.forward;
        forward.y = 0f;
        forward = forward.sqrMagnitude < 0.01f ? Vector3.forward : forward.normalized;
        Vector3 side = Vector3.Cross(Vector3.up, forward);
        for (int i = 0; i < 12; i++)
        {
            Vector3 spot = fish.transform.position + forward * ahead + side * aside + Vector3.down * (1f + i * 0.5f);
            spot.y = Mathf.Max(spot.y, 2f);
            if (!Physics.CheckCapsule(spot + Vector3.up * 0.45f, spot + Vector3.up * 1.35f, 0.5f, ~0, QueryTriggerInteraction.Ignore)) return spot;
            ahead -= 1f;
        }
        throw new Exception("No clear spot in front of " + fish.name);
    }

    static bool Inside(Vector3 point, float radius)
    {
        foreach (Collider collider in Physics.OverlapSphere(point, radius, ~0, QueryTriggerInteraction.Ignore))
            if (collider.GetComponentInParent<UnderwaterSwimController>() == null) return true;
        return false;
    }

    /// <summary>Moves the robot (feet at the position) and turns it and its camera to look at the target.</summary>
    static void Teleport(Vector3 position, Vector3 lookAt)
    {
        PlayerSaveData state = player.CaptureSaveState();
        wheel.CaptureSaveState(state);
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
        if (string.IsNullOrEmpty(folder)) folder = "Logs/RoamingFishPreviews";
        Directory.CreateDirectory(folder);
        // Overlay canvases aren't drawn by Camera.Render; put them on the camera so the HUD shows in the still.
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas || canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = view;
            canvas.planeDistance = view.nearClipPlane + 0.05f + canvas.sortingOrder * 0.0001f;
        }
        var target = new RenderTexture(1280, 720, 24);
        RenderTexture previousTarget = view.targetTexture, previousActive = RenderTexture.active;
        view.targetTexture = target;
        Canvas.ForceUpdateCanvases();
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

    /// <summary>A still from a camera put somewhere for the shot; the robot's own camera is back in place after.</summary>
    static void CaptureFrom(string name, Vector3 position, Vector3 lookAt)
    {
        if (view == null) return;
        Transform shot = view.transform;
        Vector3 wasAt = shot.position;
        Quaternion wasTurned = shot.rotation;
        shot.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
        Capture(name);
        shot.SetPositionAndRotation(wasAt, wasTurned);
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
        Debug.Log("ROAMING_FISH_FAIL: " + e.Message);
        Exit(1);
    }

    static void Exit(int code)
    {
        SessionState.EraseBool(Key);
        Application.logMessageReceived -= Count;
        EditorApplication.Exit(code);
    }
}
