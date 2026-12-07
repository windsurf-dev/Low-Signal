using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Batch check of level 2, The Sunken Freighter. Run Unity with -batchmode -projectPath &lt;project&gt; -executeMethod
/// SunkenFreighterValidation.Run, without -nographics so it can render, and not on a project open in another editor.
/// It plays DeepReach directly (no new game, so nothing is saved: it stops the moment the exit starts loading the next
/// area, before the arrival autosave) and plays the level from code, moving the robot and using its abilities:
/// BOOST unlocks on arrival; both fish patrol and one hears a loud noise; checkpoint 1 and a recharge station at the
/// crash site; the right container only opens once scanned; the light boxes reject the wrong order and open the locker
/// in the right one; the captain's door stays shut while locked; the engine room puts the LIGHT out and gives it back;
/// the keypad turns down a wrong code and takes the right one; BOOST breaks the vent grate, but not the bridge window
/// until the quest piece is taken; the door opens; a reload puts every piece back as saved; the exit refuses until the
/// quest piece is taken and then leaves for the Underwater City. Stills go to LOW_SIGNAL_PREVIEW_DIR (or
/// Logs/FreighterPreviews). Exits 0 after logging SUNKEN_FREIGHTER_PLAY_PASS, or 1.
/// </summary>
[InitializeOnLoad]
public static class SunkenFreighterValidation
{
    const string Key = "LowSignal.SunkenFreighterValidation";
    const string ScenePath = "Assets/_LowSignal/Scenes/DeepReach.unity";

    static IEnumerator routine;
    static bool finished;
    static readonly List<string> errors = new List<string>();
    static readonly Stack<IEnumerator> running = new Stack<IEnumerator>();
    static UnderwaterSwimController player;
    static AbilityWheel wheel;
    static PlayerEnergy energy;
    static Flashlight flashlight;
    static Scanner scanner;
    static Boost boost;
    static Camera view;
    static Transform stern;

    static SunkenFreighterValidation()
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

    static bool Advance()
    {
        while (running.Count > 0)
        {
            IEnumerator top = running.Peek();
            if (top.MoveNext())
            {
                if (top.Current is IEnumerator nested) { running.Push(nested); continue; }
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
            Require(errors.Count == 0, "Errors were logged: " + string.Join(" | ", errors.Take(5)));
            Debug.Log("SUNKEN_FREIGHTER_PLAY_PASS");
            Exit(0);
        }
        catch (Exception e) { Fail(e); }
    }

    static IEnumerator Wait(float seconds)
    {
        float until = Time.time + seconds;
        while (Time.time < until) yield return null;
    }

    static IEnumerator Until(Func<bool> condition, float timeout, string message)
    {
        float until = Time.time + timeout;
        while (!condition())
        {
            Require(Time.time < until, message);
            yield return null;
        }
    }

    static Vector3 S(float x, float y, float z) => stern.TransformPoint(new Vector3(x, y, z));

    static IEnumerator Steps()
    {
        yield return Wait(1f);
        player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        Require(player != null, "No robot in DeepReach");
        wheel = player.GetComponent<AbilityWheel>();
        energy = player.GetComponent<PlayerEnergy>();
        flashlight = player.GetComponent<Flashlight>();
        scanner = player.GetComponent<Scanner>();
        boost = player.GetComponent<Boost>();
        Require(wheel != null && energy != null && flashlight != null && scanner != null && boost != null && player.GetComponent<PowerFailure>() != null,
            "The robot is missing the wheel, energy, LIGHT, SCANNER, BOOST or power failure");
        view = player.GetComponentInChildren<Camera>() ?? Camera.main;
        var scene = player.gameObject.scene;
        var progress = LevelProgress.For(player);
        stern = scene.GetRootGameObjects().Single(g => g.name == "05 - Cargo wreck - MERIDIAN").transform.Find("01 - Stern and accommodation");
        var objectives = FreighterObjectives.Current;
        Require(objectives != null, "No FreighterObjectives");

        // Arrival.
        yield return Until(() => wheel.IsUnlocked(AbilityId.Boost), 5f, "BOOST didn't unlock on arrival");
        Require(objectives.Objective.Contains("SCAN"), "The first objective should point at the scan: " + objectives.Objective);
        yield return Wait(0.5f);
        Capture("01-arrival");

        // The fish patrol, and hear a loud noise.
        var fish = UnityEngine.Object.FindObjectsByType<RoamingFish>(FindObjectsSortMode.None);
        Require(fish.Length == 2, "Expected two fish, found " + fish.Length);
        var startedAt = fish.Select(f => f.transform.position).ToArray();
        yield return Wait(5f);
        for (int i = 0; i < fish.Length; i++)
        {
            Require(Vector3.Distance(startedAt[i], fish[i].transform.position) > 3f, fish[i].name + " isn't patrolling");
            Require(!InsideWall(fish[i].transform.position, 0.3f), fish[i].name + " is inside a wall at " + fish[i].transform.position);
        }
        var engineFish = fish.Single(f => f.name == "Engine room fish");
        CaptureLit("02-engine-room-fish", engineFish.transform.position + engineFish.transform.right * 7f + Vector3.up * 2f, engineFish.transform.position);
        RobotNoise.Make(engineFish.transform.position + Vector3.right * 3f, RobotNoise.BoostRadius);
        Require(engineFish.IsHunting, "The engine room fish didn't come for a loud noise close by");
        // Out of the way for the rest: they'd bite while the robot is moved about.
        foreach (var f in fish) f.gameObject.SetActive(false);

        // Crash site: checkpoint 1 and a recharge station.
        var checkpoints = UnityEngine.Object.FindObjectsByType<Checkpoint>(FindObjectsSortMode.None);
        Require(checkpoints.Length == 3, "Expected three checkpoints, found " + checkpoints.Length);
        var first = checkpoints.Single(c => c.Flag == "checkpoint:1");
        Vector3 crash = first.GetComponent<Collider>().bounds.center;
        Teleport(crash - Vector3.up * 0.9f, crash + Vector3.forward * 10f);
        yield return Until(() => progress.Has("checkpoint:1"), 3f, "Checkpoint 1 wasn't reached");
        var station = UnityEngine.Object.FindObjectsByType<RechargeStation>(FindObjectsSortMode.None).OrderBy(s => Vector3.Distance(s.Focus, crash)).First();
        energy.Consume(energy.MaxEnergy * 0.6f);
        Teleport(station.Focus + (crash - station.Focus).normalized * 2f - Vector3.up * 1.2f, station.Focus);
        yield return Wait(0.2f);
        station.Interact(player);
        yield return Until(() => energy.Energy01 > 0.99f, 5f, "The crash site station didn't recharge the robot");
        CaptureLit("03-crash-site", crash + Vector3.up * 3f - Vector3.forward * 4f, first.transform.position);

        // Cargo hold: the container with code A opens only once scanned.
        var container = UnityEngine.Object.FindFirstObjectByType<CargoContainer>();
        Require(UnityEngine.Object.FindObjectsByType<ScanTarget>(FindObjectsSortMode.None).Length == 1, "Only the one container should answer a scan");
        Teleport(container.Focus + container.transform.right * 1.2f - Vector3.up * 1.2f, container.transform.position + Vector3.up * 2f);
        yield return Wait(0.3f);
        Require(!container.Available, "The container could be opened before it was scanned");
        Require(scanner.Use(), "The SCANNER wouldn't sweep");
        yield return Until(() => container.Scanned, 4f, "The scan didn't find the container");
        yield return Until(() => Offered() == container, 2f, "The F prompt didn't offer the scanned container");
        container.Interact(player);
        Require(progress.Has(FreighterFlags.FragmentA), "Opening the container didn't give code A");
        yield return Wait(1.2f);
        Require(container.transform.Find("Data tablet").gameObject.activeSelf, "The data tablet didn't show");
        Require(objectives.KnownCode.Contains(objectives.FragmentA), "The objective panel doesn't show code A: " + objectives.KnownCode);
        CaptureLit("04-cargo-container-open", container.Focus + container.transform.right * 6f + Vector3.up * 2f, container.transform.position + Vector3.up * 2f);
        CaptureLit("04b-cargo-hold", S(-10f, 8f, 0f), S(-30f, 3f, 0f));

        // Crew quarters: the light boxes, in the wrong order and then the right one.
        var locker = UnityEngine.Object.FindFirstObjectByType<CrewLocker>();
        var boxes = locker.Boxes.OrderBy(b => b.Order).ToArray();
        Require(boxes.Length == 3 && boxes.Select(b => b.Order).SequenceEqual(new[] { 1, 2, 3 }), "The locker needs light boxes 1, 2 and 3");
        energy.Restore(energy.MaxEnergy);
        flashlight.SetOn(true);
        Require(flashlight.IsOn, "The LIGHT wouldn't come on");
        AimAt(boxes[2]);
        yield return Until(() => HudToast.Showing == "SEQUENCE REJECTED", 6f, "Charging box 3 first wasn't rejected");
        Teleport(S(-44f, 11.6f, 0f), S(-50f, 12f, 0f));
        yield return null;
        Require(boxes.All(b => !b.Charged) && locker.Next == 1, "A rejected sequence should empty every box");
        foreach (var box in boxes)
        {
            energy.Restore(energy.MaxEnergy);
            AimAt(box);
            yield return Until(() => box.Charged, 6f, "Light box " + box.Order + " didn't charge in the beam");
            if (box.Order == 3) Capture("05-light-box-lit");
        }
        Require(locker.Solved && progress.Has(FreighterFlags.BoxesSolved), "The right order didn't unlock the locker");
        yield return Wait(1.3f);
        Teleport(locker.Focus + locker.transform.forward * 1.8f - Vector3.up * 1.2f, locker.Focus);
        yield return Until(() => Offered() == locker, 2f, "The F prompt didn't offer the open locker");
        locker.Interact(player);
        Require(progress.Has(FreighterFlags.FragmentB), "The locker didn't give code B");
        CaptureLit("06-crew-quarters", S(-38.5f, 15.5f, -6f), S(-50f, 12f, 2f));
        flashlight.SetOn(false);

        // The captain's door stays shut while it's locked; checkpoint 3 is in front of it.
        var door = UnityEngine.Object.FindFirstObjectByType<CaptainDoor>();
        Vector3 vestibule = door.transform.position - door.transform.forward * 3f + Vector3.up * 0.2f;
        Teleport(vestibule, door.transform.position + Vector3.up * 1.5f);
        yield return Until(() => progress.Has(FreighterFlags.CaptainsDeck), 3f, "Checkpoint 3 wasn't reached in front of the captain's door");
        yield return Wait(1.5f);
        Require(door.Open < 0.05f, "The captain's door opened while locked");

        // Engine room: the LIGHT goes out, and comes back on the way out.
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-24f, 5.4f, 0f), S(-40f, 5f, 0f));
        flashlight.SetOn(true);
        yield return Wait(0.2f);
        Teleport(S(-37f, 5.4f, -5f), S(-50f, 6f, -5f));
        yield return Until(() => flashlight.Suppressed, 2f, "The engine room didn't put the LIGHT out");
        Require(!flashlight.IsOn, "The LIGHT stayed on in the blackout");
        flashlight.Use();
        Require(!flashlight.IsOn, "The LIGHT could be switched on in the blackout");
        yield return Wait(0.5f);
        Capture("07-engine-room-blackout");
        CaptureLit("07b-engine-room", S(-34f, 8.5f, 8f), S(-55f, 4f, -3f));
        Teleport(S(-26f, 5.4f, 0f), S(-14f, 5f, 0f));
        yield return Until(() => !flashlight.Suppressed && flashlight.IsOn, 2f, "The LIGHT didn't come back on leaving the engine room");
        flashlight.SetOn(false);

        // The access panel: a wrong code is turned down, the right one opens the captain's door.
        var panel = UnityEngine.Object.FindFirstObjectByType<CodePanel>();
        Teleport(S(-45f, 1.6f, 6.4f), panel.Focus);
        yield return Until(() => Offered() == panel, 2f, "The F prompt didn't offer the access panel");
        panel.Interact(player);
        Require(CodeKeypad.IsOpen && !player.enabled && InteractionPrompt.PanelOwnsInput, "The keypad didn't take over the controls");
        foreach (char c in "1234") CodeKeypad.Press(c);
        Require(CodeKeypad.Typed == "1234", "The keypad didn't take the digits: " + CodeKeypad.Typed);
        CodeKeypad.Press('\n');
        Require(!panel.Unlocked, "A wrong code unlocked the door");
        yield return Wait(1.2f);
        Require(CodeKeypad.Typed == "", "A wrong code wasn't cleared");
        CodeKeypad.Press('9');
        CodeKeypad.Press('\b');
        Require(CodeKeypad.Typed == "", "BACKSPACE didn't erase");
        foreach (char c in objectives.Code.Substring(0, 3)) CodeKeypad.Press(c);
        yield return null;
        Capture("08-keypad");
        CodeKeypad.Press(objectives.Code[3]);
        CodeKeypad.Press('\n');
        Require(panel.Unlocked && progress.Has(FreighterFlags.DoorUnlocked), "The right code didn't unlock the captain's door");
        yield return Until(() => !CodeKeypad.IsOpen, 3f, "The keypad didn't close after the right code");
        yield return null;
        Require(player.enabled && !InteractionPrompt.Blocked, "The controls didn't come back after the keypad");

        // The vent grate: BOOST through it.
        var breakpoints = UnityEngine.Object.FindObjectsByType<Breakpoint>(FindObjectsSortMode.None);
        var grate = breakpoints.Single(b => b.Flag == FreighterFlags.VentHatch);
        var window = breakpoints.Single(b => b.Flag == "breakpoint:bridge-window");
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-54.5f, 7.2f, -2.1f), S(-57.9f, 8.05f, -2.1f));
        yield return Wait(0.3f);
        Require(boost.Use(), "BOOST wouldn't fire");
        yield return Until(() => grate.IsBroken, 2f, "BOOST didn't break the vent grate");
        Require(progress.Has(FreighterFlags.VentHatch), "The broken grate wasn't recorded");
        yield return Wait(0.5f);
        CaptureLit("09-vent-grate-broken", S(-52f, 8.5f, 2f), S(-58.5f, 8f, -2.1f));
        Vector3 cell = S(SunkenFreighterBuilder.MazeCell(1, 1).x, SunkenFreighterBuilder.MazeCell(1, 1).y, SunkenFreighterBuilder.MazeCell(1, 1).z);
        CaptureLit("10-vent-maze", cell, S(SunkenFreighterBuilder.MazeCell(2, 0).x, 18.8f, SunkenFreighterBuilder.MazeCell(2, 0).z));

        // The door opens now.
        Teleport(vestibule, door.transform.position + Vector3.up * 1.5f);
        yield return Until(() => door.Open > 0.95f, 4f, "The unlocked captain's door didn't open");
        CaptureLit("11-captains-door", vestibule + Vector3.up * 1.2f - door.transform.forward * 1f, door.transform.position + door.transform.forward * 6f + Vector3.up * 1.5f);

        // The exit and the window wait for the quest piece.
        var exit = UnityEngine.Object.FindFirstObjectByType<LevelExit>();
        Require(exit.Destination == "UnderwaterCity" && Application.CanStreamedLevelBeLoaded(exit.Destination), "The exit should lead to the Underwater City");
        Teleport(exit.GetComponent<Collider>().bounds.center - Vector3.up * 0.9f, S(-50f, 25f, 0f));
        yield return Until(() => HudToast.Showing == "NOT YET", 2f, "The exit didn't say the quest piece is still needed");
        Require(!SaveGameService.Instance.IsLoading, "The exit left without the quest piece");
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-44.2f, 24.7f, 0f), S(-40.1f, 25.3f, 0f));
        yield return Wait(2.6f);
        Require(!window.Breakable, "The bridge window could be broken before the quest piece was taken");
        Require(boost.Use(), "BOOST wouldn't fire at the window");
        yield return Wait(1f);
        Require(!window.IsBroken, "The bridge window broke before the quest piece was taken");

        // The quest piece.
        var piece = UnityEngine.Object.FindFirstObjectByType<QuestPiece>();
        Teleport(S(-46f, 23.4f, -1.8f), piece.Focus);
        yield return Until(() => Offered() == piece, 2f, "The F prompt didn't offer the quest piece");
        CaptureLit("12-captains-deck", S(-53f, 26f, -6f), piece.Focus);
        piece.Interact(player);
        Require(progress.Has(FreighterFlags.QuestPiece) && objectives.Objective.Contains("window"), "Taking the quest piece didn't move the objective on");

        // A reload puts every piece back as it was saved.
        var saved = new List<string>();
        LevelProgress.Capture(scene, saved);
        LevelProgress.Restore(scene, new List<string>());
        yield return null;
        Require(!grate.IsBroken && !container.IsOpen && !locker.Solved && !panel.Unlocked && !piece.Recovered && boxes.All(b => !b.Charged),
            "Loading an empty progress didn't put the pieces back");
        Require(grate.GetComponentsInChildren<Collider>().All(c => c.enabled), "A mended grate should be solid again");
        LevelProgress.Restore(scene, saved);
        yield return null;
        Require(grate.IsBroken && !window.IsBroken && container.IsOpen && locker.Solved && locker.Taken && panel.Unlocked && piece.Recovered && boxes.All(b => b.Charged),
            "Loading the saved progress didn't restore the pieces");

        // Out through the window, which carries the robot on into the exit: stop as soon as the next area starts
        // loading, before it autosaves.
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-44.2f, 24.7f, 0f), S(-40.1f, 25.3f, 0f));
        yield return Wait(2.6f);
        Require(window.Breakable, "The bridge window should give way once the quest piece is taken");
        Require(boost.Use(), "BOOST wouldn't fire at the window");
        yield return Until(() => window.IsBroken, 2f, "BOOST didn't break the bridge window after the quest piece");
        yield return Until(() => SaveGameService.Instance.IsLoading, 3f, "BOOSTing out through the window didn't reach the exit to the Underwater City");
        Debug.Log("SUNKEN_FREIGHTER: exit started loading " + exit.Destination);
    }

    /// <summary>
    /// What the F prompt would offer: the nearest interactable in reach with a clear line. (The prompt itself only acts
    /// with the game window focused and the cursor locked, which batch mode never is.)
    /// </summary>
    static Interactable Offered() => UnityEngine.Object.FindFirstObjectByType<InteractionPrompt>()?.Nearest();

    /// <summary>Puts the robot in front of a light box, a few metres off, looking at it.</summary>
    static void AimAt(LightBox box)
    {
        Vector3 at = box.transform.position + box.transform.forward * 3f;
        Teleport(at - Vector3.up * 1.2f, box.transform.position);
    }

    static bool InsideWall(Vector3 point, float radius)
    {
        foreach (Collider c in Physics.OverlapSphere(point, radius, ~0, QueryTriggerInteraction.Ignore))
            if (c.GetComponentInParent<UnderwaterSwimController>() == null && c.GetComponentInParent<RoamingFish>() == null) return true;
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
        var body = player.GetComponent<Rigidbody>();
        if (body != null && !body.isKinematic) body.linearVelocity = Vector3.zero;
    }

    static void Capture(string name)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || view == null) return;
        string folder = Environment.GetEnvironmentVariable("LOW_SIGNAL_PREVIEW_DIR");
        if (string.IsNullOrEmpty(folder)) folder = "Logs/FreighterPreviews";
        Directory.CreateDirectory(folder);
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

    /// <summary>A still from a camera put somewhere for the shot, with a bright light beside it to show the layout.</summary>
    static void CaptureLit(string name, Vector3 position, Vector3 lookAt)
    {
        if (view == null) return;
        var lamp = new GameObject("Still light").AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.range = 40f;
        lamp.intensity = 12f;
        lamp.transform.position = position + Vector3.up * 1f;
        Transform shot = view.transform;
        Vector3 wasAt = shot.position;
        Quaternion wasTurned = shot.rotation;
        shot.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
        Capture(name);
        shot.SetPositionAndRotation(wasAt, wasTurned);
        UnityEngine.Object.DestroyImmediate(lamp.gameObject);
    }

    static void Count(string message, string stackTrace, LogType type)
    {
        // Giannis's seabed terrain data can't be read (see the report); it isn't part of this check.
        if (message.Contains("Extended seabed.asset")) return;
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
        Debug.Log("SUNKEN_FREIGHTER_PLAY_FAIL: " + e.Message);
        Exit(1);
    }

    static void Exit(int code)
    {
        SessionState.EraseBool(Key);
        Application.logMessageReceived -= Count;
        EditorApplication.Exit(code);
    }
}
