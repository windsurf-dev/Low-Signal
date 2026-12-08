using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Batch check of level 2, The Sunken Freighter. Run Unity with -batchmode -projectPath &lt;project&gt; -executeMethod
/// SunkenFreighterValidation.Run, without -nographics so it can render, and not on a project open in another editor.
/// It plays DeepReach directly (no new game, so nothing is saved; the exit's travel starts a session, which the check
/// switches off again before the Underwater City's arrival autosave) and plays the level from code, moving the robot
/// and using its abilities: BOOST unlocks on arrival and the objective is to carry on through the cave until
/// checkpoint 1; both fish patrol, come for a loud noise in their rooms and never follow the robot out; at checkpoint 1
/// the internal system scans the wreck and tells of the coded lock and the cracked hull before the first objective is
/// announced; a recharge station at the crash site; the right container only opens once scanned; the light boxes reject
/// the wrong order and open the locker in the right one; the captain's door stays shut while locked; the engine room is
/// dark but the LIGHT works there; the keypad turns down a wrong code and takes the right one; BOOST breaks the vent
/// grate, but not the bridge window until the data entry is taken; the door opens; a reload puts every piece back as
/// saved; the exit refuses until the data entry is taken; then the exit cutscene: the controls and HUD go, the voice says
/// a city is near, the robot swims off, the screen goes black, the Underwater City loads and fades in with the robot in
/// control. Stills go to LOW_SIGNAL_PREVIEW_DIR (or Logs/FreighterPreviews). Exits 0 after logging
/// SUNKEN_FREIGHTER_PLAY_PASS, or 1.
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

        // The keypad's number row: the Input System lists 1 to 9 and then 0, so each digit needs its own key.
        for (int d = 0; d <= 9; d++)
            Require(CodeKeypad.DigitKey(d).ToString() == "Digit" + d, "The keypad reads digit " + d + " from " + CodeKeypad.DigitKey(d));

        // Arrival.
        yield return Until(() => wheel.IsUnlocked(AbilityId.Boost), 5f, "BOOST didn't unlock on arrival");
        Require(objectives.Objective.Contains("Continue through the cave"), "The first objective should be to carry on through the cave: " + objectives.Objective);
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
        var holdFish = fish.Single(f => f.name == "Cargo hold fish");
        CaptureLit("02-engine-room-fish", engineFish.transform.position + engineFish.transform.right * 7f + Vector3.up * 2f, engineFish.transform.position);
        // Each keeps to its own room: a loud noise beside it there brings it, but it lets the robot go at the way out.
        foreach (var f in fish)
            Require(f.territory != null && f.InTerritory(f.transform.position), f.name + " has no room of its own, or is out of it");
        // The engine room's TOO FAR AHEAD warning is checked further on (it repeats only after 25 s): keep it out of this.
        var warnings = UnityEngine.Object.FindObjectsByType<AreaWarning>(FindObjectsSortMode.None);
        foreach (var w in warnings) w.enabled = false;
        yield return LeaveRoom(holdFish, engineFish, S(-20f, 14f, 0f), "up through the hatch");
        yield return LeaveRoom(holdFish, engineFish, S(-37f, 2f, 0f), "into the engine room");
        yield return LeaveRoom(holdFish, engineFish, S(-3f, 5f, 0f), "out of the break");
        yield return LeaveRoom(engineFish, holdFish, S(-27f, 2f, 0f), "back into the hold");
        energy.Restore(energy.MaxEnergy);
        foreach (var w in warnings) w.enabled = true;
        // Out of the way for the rest: they'd bite while the robot is moved about.
        foreach (var f in fish) f.gameObject.SetActive(false);

        // Crash site: checkpoint 1 and a recharge station.
        var checkpoints = UnityEngine.Object.FindObjectsByType<Checkpoint>(FindObjectsSortMode.None);
        Require(checkpoints.Length == 3, "Expected three checkpoints, found " + checkpoints.Length);
        var first = checkpoints.Single(c => c.Flag == "checkpoint:1");
        Vector3 crash = first.GetComponent<Collider>().bounds.center;
        Teleport(crash - Vector3.up * 0.9f, crash + Vector3.forward * 10f);
        yield return Until(() => progress.Has("checkpoint:1"), 3f, "Checkpoint 1 wasn't reached");
        // Out of the cave: the internal system scans the wreck and says what it found; only then do the freighter's own
        // objectives start, announced as new.
        Require(objectives.Objective.Contains("scanning the wreck"), "Until the wreck scan is heard the objective should wait on it: " + objectives.Objective);
        yield return Until(() => MissionBriefing.Playing == SoundId.FreighterBriefing, 2f, "Reaching checkpoint 1 didn't start the wreck scan transmission");
        var heard = new List<string>();
        string line = "";
        bool scanShot = false;
        for (float started = Time.time; MissionBriefing.IsPlaying; )
        {
            Require(Time.time - started < 30f, "The wreck scan transmission didn't end");
            // Waiting on the scan is never announced (the first objective is queued as the voice closes, held until it's gone).
            Require(!(ObjectiveAlert.Showing ?? "").Contains("scanning the wreck"), "Waiting on the wreck scan was announced as an objective");
            // The subtitle types out: a line is done when the next one starts.
            string now = MissionBriefing.Subtitle ?? "";
            if (now.Length > 0 && !now.StartsWith(line)) heard.Add(line);
            if (now.Length > 0) line = now;
            if (!scanShot && MissionBriefing.Clock > 9f)
            {
                Capture("03a-wreck-scan");
                scanShot = true;
            }
            yield return null;
        }
        heard.Add(line);
        Debug.Log("SUNKEN_FREIGHTER: the wreck scan said: " + string.Join(" / ", heard));
        Require(heard.Any(l => l.Contains("code")) && heard.Any(l => l.Contains("cracked")) && heard.Any(l => l.Contains("data entry")),
            "The wreck scan should tell of the data entry, the coded lock and the cracked hull: " + string.Join(" / ", heard));
        Require(progress.Has(FreighterFlags.WreckScanned), "Hearing the wreck scan out wasn't recorded");
        Require(objectives.Objective.Contains("SCAN"), "After the wreck scan the objective should point at the SCANNER: " + objectives.Objective);
        yield return Until(() => (ObjectiveAlert.Showing ?? "").Contains("NEW OBJECTIVE") && ObjectiveAlert.Showing.Contains(objectives.Objective), 2f,
            "The end of the wreck scan didn't announce the first objective as new: " + (ObjectiveAlert.Showing ?? "nothing showing"));
        var station = UnityEngine.Object.FindObjectsByType<RechargeStation>(FindObjectsSortMode.None).OrderBy(s => Vector3.Distance(s.Focus, crash)).First();
        energy.Consume(energy.MaxEnergy * 0.6f);
        Teleport(station.Focus + (crash - station.Focus).normalized * 2f - Vector3.up * 1.2f, station.Focus);
        yield return Wait(0.2f);
        station.Interact(player);
        yield return Until(() => energy.Energy01 > 0.99f, 5f, "The crash site station didn't recharge the robot");
        CaptureLit("03-crash-site", crash + Vector3.up * 3f - Vector3.forward * 4f, first.transform.position);

        // Going ahead too early: the engine room and the vents each warn that they come later, and say what's first.
        foreach (var (area, at, look) in new[] { ("The engine room", S(-37f, 5.4f, -5f), S(-50f, 6f, -5f)), ("The vents", S(-59.4f, 18.2f, -2.1f), S(-55f, 18.2f, 2f)) })
        {
            yield return Until(() => ObjectiveAlert.Showing == null, 8f, "A banner was still up before going into " + area);
            Teleport(at, look);
            yield return Until(() => (ObjectiveAlert.Showing ?? "").Contains("TOO FAR AHEAD"), 2f, area + " didn't warn that it comes later");
            Require(ObjectiveAlert.Showing.Contains(area + " comes later") && ObjectiveAlert.Showing.Contains(objectives.Objective),
                area + "'s warning should say it comes later and give the objective: " + ObjectiveAlert.Showing);
            if (area == "The engine room")
            {
                yield return Wait(0.5f);
                Capture("03b-too-far-ahead");
            }
            Teleport(crash - Vector3.up * 0.9f, crash + Vector3.forward * 10f);
            yield return Wait(0.3f);
        }
        yield return Until(() => ObjectiveAlert.Showing == null, 8f, "The warning banner didn't go away");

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
        yield return Until(() => (ObjectiveAlert.Showing ?? "").Contains("NEW OBJECTIVE") && ObjectiveAlert.Showing.Contains(objectives.Objective), 2f,
            "No !! NEW OBJECTIVE !! banner for the new objective: " + objectives.Objective);
        yield return Wait(0.5f);
        Capture("04a-new-objective");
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

        // Engine room: dark, but the LIGHT works there (and stays on through it).
        var dark = UnityEngine.Object.FindFirstObjectByType<BlackoutZone>();
        Require(dark != null, "The engine room has no BlackoutZone");
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-24f, 5.4f, 0f), S(-40f, 5f, 0f));
        flashlight.SetOn(false);
        yield return Wait(0.2f);
        Teleport(S(-37f, 5.4f, -5f), S(-50f, 6f, -5f));
        yield return Until(() => dark.RobotInside && dark.AmbientShown < 0.2f, 3f, "The engine room didn't go dark");
        Require(!flashlight.Suppressed, "The engine room still puts the LIGHT out");
        Require(HudToast.Showing != "ENGINE ROOM", "The engine room still says the LIGHT is offline");
        Require(flashlight.Use() && flashlight.IsOn, "The LIGHT wouldn't come on in the engine room");
        yield return Wait(0.6f);
        Require(flashlight.IsOn && !flashlight.Suppressed, "The LIGHT went out in the engine room");
        Capture("07-engine-room-dark");
        CaptureLit("07b-engine-room", S(-34f, 8.5f, 8f), S(-55f, 4f, -3f));
        Teleport(S(-26f, 5.4f, 0f), S(-14f, 5f, 0f));
        yield return Until(() => !dark.RobotInside && dark.AmbientShown > 0.99f, 3f, "The dark didn't lift leaving the engine room");
        Require(flashlight.IsOn, "The LIGHT went out leaving the engine room");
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

        // The exit and the window wait for the data entry.
        var exit = UnityEngine.Object.FindFirstObjectByType<LevelExit>();
        Require(exit.Destination == "UnderwaterCity" && Application.CanStreamedLevelBeLoaded(exit.Destination), "The exit should lead to the Underwater City");
        Teleport(exit.GetComponent<Collider>().bounds.center - Vector3.up * 0.9f, S(-50f, 25f, 0f));
        yield return Until(() => HudToast.Showing == "NOT YET", 2f, "The exit didn't say the data entry is still needed");
        Require(!SaveGameService.Instance.IsLoading && !ExitCutscene.IsPlaying, "The exit left without the data entry");
        Require(objectives.Objective.Contains("data entry"), "The objective should name the data entry: " + objectives.Objective);
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-44.2f, 24.7f, 0f), S(-40.1f, 25.3f, 0f));
        yield return Wait(2.6f);
        Require(!window.Breakable, "The bridge window could be broken before the data entry was taken");
        Require(boost.Use(), "BOOST wouldn't fire at the window");
        yield return Wait(1f);
        Require(!window.IsBroken, "The bridge window broke before the data entry was taken");

        // The data entry.
        var piece = UnityEngine.Object.FindFirstObjectByType<QuestPiece>();
        Teleport(S(-46f, 23.4f, -1.8f), piece.Focus);
        yield return Until(() => Offered() == piece, 2f, "The F prompt didn't offer the data entry");
        Require(piece.Prompt == "RECOVER DATA ENTRY", "The F prompt should say RECOVER DATA ENTRY: " + piece.Prompt);
        CaptureLit("12-captains-deck", S(-53f, 26f, -6f), piece.Focus);
        piece.Interact(player);
        Require(progress.Has(FreighterFlags.QuestPiece) && objectives.Objective.Contains("window"), "Taking the data entry didn't move the objective on");
        yield return Until(() => HudToast.Showing == "DATA ENTRY", 4f, "Taking the data entry should say so: " + HudToast.Showing);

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

        // Out through the window, which carries the robot on into the exit and its cutscene.
        energy.Restore(energy.MaxEnergy);
        Teleport(S(-44.2f, 24.7f, 0f), S(-40.1f, 25.3f, 0f));
        yield return Wait(2.6f);
        Require(window.Breakable, "The bridge window should give way once the data entry is taken");
        Require(boost.Use(), "BOOST wouldn't fire at the window");
        yield return Until(() => window.IsBroken, 2f, "BOOST didn't break the bridge window after the data entry");
        yield return ExitToCity(exit);
    }

    /// <summary>
    /// The exit cutscene: the controls and HUD go and the robot turns to its heading; the voice says a city is near;
    /// the robot swims off that way and the screen goes black before the Underwater City starts loading. The travel
    /// starts a save session: it's switched off at once, so the city's arrival autosave never touches the player's
    /// save. Then the city fades in with the robot there and in control.
    /// </summary>
    static IEnumerator ExitToCity(LevelExit exit)
    {
        var cutscene = exit.GetComponent<ExitCutscene>();
        Require(cutscene != null && cutscene.Heading != null, "The exit has no cutscene, or the cutscene no heading");
        yield return Until(() => ExitCutscene.IsPlaying, 3f, "BOOSTing out through the window didn't start the exit cutscene");
        Require(!SaveGameService.Instance.IsLoading, "The exit loaded the next area straight away, without the cutscene");
        yield return null;
        Require(player.OnAutopilot && !wheel.enabled && player.LookBlocked, "The exit cutscene didn't take the controls");
        var shown = UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Where(c => c.isRootCanvas && c.enabled && c.sortingOrder < 100 && c.GetComponentsInChildren<UnityEngine.UI.Graphic>().Any(g => g.enabled && g.color.a > 0.05f))
            .Select(c => c.name).ToArray();
        Require(shown.Length == 0, "The exit cutscene left the HUD up: " + string.Join(", ", shown));

        yield return Until(() => MissionBriefing.Playing == SoundId.CityBriefing, 4f, "The exit cutscene's voice didn't start (stage " + ExitCutscene.Stage + ")");
        var heard = new List<string>();
        string line = "";
        bool voiceShot = false;
        for (float started = Time.time; MissionBriefing.IsPlaying; )
        {
            Require(Time.time - started < 15f, "The exit cutscene's voice didn't end");
            Require(player.OnAutopilot, "The robot came off autopilot during the voice");
            string now = MissionBriefing.Subtitle ?? "";
            if (now.Length > 0 && !now.StartsWith(line)) heard.Add(line);
            if (now.Length > 0) line = now;
            if (!voiceShot && MissionBriefing.Clock > 6f)
            {
                Capture("13-exit-cutscene-voice");
                voiceShot = true;
            }
            yield return null;
        }
        heard.Add(line);
        Debug.Log("SUNKEN_FREIGHTER: the exit cutscene said: " + string.Join(" / ", heard));
        Require(heard.Any(l => l.Contains("underwater city")), "The exit cutscene should say there's an underwater city nearby: " + string.Join(" / ", heard));

        Vector3 setOff = player.transform.position;
        yield return Until(() => ExitCutscene.Stage == "Swim", 2f, "The robot didn't swim off after the voice (stage " + ExitCutscene.Stage + ")");
        Vector3 toward = cutscene.Way(setOff);
        yield return Wait(1.2f);
        Require(player.Mode == UnderwaterSwimController.MovementMode.Swim && player.OnAutopilot, "The robot isn't swimming on autopilot: " + player.Mode);
        Vector3 moved = player.transform.position - setOff;
        // The jets spin up for half a second and then accelerate: a couple of metres by now, and over 20 by the fade.
        Require(Vector3.Dot(moved, toward) > 2f, "The robot didn't swim off toward the city: moved " + moved);
        Capture("14-exit-cutscene-swim");
        yield return Until(() => ScreenFade.Alpha > 0.4f && ScreenFade.Alpha < 0.9f, 4f, "The screen didn't start fading to black");
        Capture("15-exit-cutscene-fading");
        Require(!SaveGameService.Instance.IsLoading, "The next area started loading before the screen was black");
        yield return Until(() => SaveGameService.Instance.IsLoading, 4f, "The exit cutscene didn't travel on once the screen was black");
        // Before the city's arrival autosave: this check mustn't write the player's save.
        foreach (string field in new[] { "sessionActive", "saveOnArrival" })
            typeof(SaveGameService).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(SaveGameService.Instance, false);
        Require(ScreenFade.Alpha >= 1f, "The next area started loading before the screen was fully black: " + ScreenFade.Alpha);
        float swum = Vector3.Distance(setOff, player.transform.position);
        Require(swum > 20f, "The robot only swam " + swum.ToString("0.0") + " m before the fade");
        Debug.Log("SUNKEN_FREIGHTER: the robot swam " + swum.ToString("0.0") + " m toward the city; loading " + exit.Destination);

        // The city: still black while it loads, then fading in with the robot there and in control.
        yield return Until(() => !SaveGameService.Instance.IsLoading && SceneManager.GetActiveScene().name == "UnderwaterCity", 30f, "The Underwater City didn't load");
        Require(ScreenFade.Showing && ScreenFade.Alpha > 0.9f, "The screen wasn't black as the city appeared: " + ScreenFade.Alpha);
        Require(!ExitCutscene.IsPlaying, "The exit cutscene was still playing in the city");
        yield return Until(() => ScreenFade.Alpha > 0.2f && ScreenFade.Alpha < 0.8f, 3f, "The city didn't start fading in");
        player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        Require(player != null && player.gameObject.scene.name == "UnderwaterCity", "No robot in the Underwater City");
        view = player.GetComponentInChildren<Camera>() ?? Camera.main;
        Capture("16-city-fading-in");
        yield return Until(() => !ScreenFade.Showing, 3f, "The city didn't finish fading in");
        Require(player.enabled && !player.OnAutopilot && !player.LookBlocked && player.GetComponent<AbilityWheel>().enabled,
            "The robot wasn't in control in the city");
        Require(!SaveGameService.Instance.SessionActive, "The check left a save session running in the city");
        yield return Wait(1f);
        Capture("17-city-arrival");
        Debug.Log("SUNKEN_FREIGHTER: arrived in the Underwater City at " + player.transform.position);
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

    /// <summary>
    /// Brings the fish after the robot with a loud noise beside it in its room, then puts the robot outside the room, the
    /// given way: the fish must let it go at once, pay it no attention out there (noise and all) and keep its whole body
    /// in the room. The other fish is kept out of it.
    /// </summary>
    static IEnumerator LeaveRoom(RoamingFish fish, RoamingFish other, Vector3 outside, string way)
    {
        other.gameObject.SetActive(false);
        Require(!fish.InTerritory(outside + Vector3.up * 1.2f), "The spot " + way + " is inside " + fish.name + "'s room");
        Require(!InsideWall(outside + Vector3.up * 1.2f, 0.9f), "The spot " + way + " is inside a wall");
        Vector3 beside = Vector3.zero;
        bool found = false;
        foreach (Vector3 offset in new[] { fish.transform.right * 5f, -fish.transform.right * 5f, Vector3.up * 4.5f, Vector3.down * 4.5f, -fish.transform.forward * 7f })
        {
            beside = fish.transform.position + offset;
            if (fish.InTerritory(beside) && !InsideWall(beside, 1f)) { found = true; break; }
        }
        Require(found, "Nowhere clear beside " + fish.name + " at " + fish.transform.position);
        Teleport(beside - Vector3.up * 1.2f, fish.transform.position);
        yield return Wait(0.1f);
        RobotNoise.Make(player.transform.position, RobotNoise.BoostRadius);
        Require(fish.IsHunting, fish.name + " didn't come for a loud noise beside it in its room");
        yield return Wait(0.15f);
        Teleport(outside, fish.transform.position);
        yield return Until(() => !fish.IsHunting && !fish.IsSuspicious, 1f, fish.name + " kept after the robot " + way);
        float until = Time.time + 6f, nextNoise = 0f;
        while (Time.time < until)
        {
            if (Time.time >= nextNoise) { RobotNoise.Make(player.transform.position, RobotNoise.BoostRadius); nextNoise = Time.time + 1f; }
            Require(!fish.IsHunting && !fish.IsSuspicious, fish.name + " came after the robot " + way + " (" + fish.State + ")");
            Vector3 tail = fish.transform.position - fish.transform.forward * 2.5f;
            Require(fish.InTerritory(fish.Head) && fish.InTerritory(tail), fish.name + " swam out of its room, to " + fish.transform.position);
            yield return null;
        }
        Debug.Log("SUNKEN_FREIGHTER: " + fish.name + " let the robot go " + way + " and kept to its room.");
        other.gameObject.SetActive(true);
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
            if (!canvas.isRootCanvas || canvas.renderMode == RenderMode.WorldSpace) continue;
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
