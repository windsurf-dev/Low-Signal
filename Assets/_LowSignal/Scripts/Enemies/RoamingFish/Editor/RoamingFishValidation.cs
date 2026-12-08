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
/// Batch check of the UnderwaterCity's roaming fish, angler fish, camouflage, sonar, scanner and blueprint caches. Run Unity with
/// -batchmode -projectPath &lt;project&gt; -executeMethod RoamingFishValidation.Run, without -nographics so it can
/// render, and not on a project open in another editor. It plays the city directly (no new game, so the save file is
/// never written) and drives the robot by moving it and using its abilities from code:
/// CAMO unlocks on arrival; the fish patrol and keep out of walls; a fish spots the robot, chases, bites (energy lost,
/// robot knocked away) and gives up once it is gone; camouflage hides the robot from a fish, the light breaks it and a
/// bump gives it away; a sonar ping drops the cloak and brings a fish to look but finds no caches, while a scan finds a
/// cache in range (not one out of range) and an angler's lure alike, which the sonar then tells apart; the anglers hold
/// still at their posts, strike fast when the robot comes close and go back afterwards; a cache downloads and saves;
/// and a bite on a flat battery ends in SIGNAL LOST. It saves a still of each step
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
    static Scanner scanner;
    static RobotGlow glow;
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
        scanner = player.GetComponent<Scanner>();
        power = player.GetComponent<PowerFailure>();
        view = player.GetComponentInChildren<Camera>();
        tracker = UnityEngine.Object.FindFirstObjectByType<BlueprintTracker>();
        Require(camo != null, "The player has no Camouflage");
        Require(power != null, "The city's player has no PowerFailure");
        Require(tracker != null, "The city has no BlueprintTracker");

        // Pitch black: no light but what things give off themselves, the robot's own glow among them.
        Require(RenderSettings.ambientLight.maxColorComponent < 0.001f && RenderSettings.reflectionIntensity < 0.001f
            && RenderSettings.fogColor.maxColorComponent < 0.001f, "The city isn't pitch black: ambient " + RenderSettings.ambientLight
            + ", reflections " + RenderSettings.reflectionIntensity + ", fog " + RenderSettings.fogColor);
        Require(!UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Any(l => l.type == LightType.Directional && l.isActiveAndEnabled),
            "Light from the surface still reaches the city");
        glow = player.GetComponent<RobotGlow>();
        Require(glow != null && glow.Lamp != null && glow.Lamp.isActiveAndEnabled, "The robot gives off no light of its own");

        // Arrival: CAMO unlocks with a toast.
        var unlocker = UnityEngine.Object.FindFirstObjectByType<AbilityUnlockOnArrival>();
        Require(wheel.IsUnlocked(AbilityId.Camo), "CAMO wasn't unlocked on arriving in the city (unlocker "
            + (unlocker == null ? "missing" : unlocker.isActiveAndEnabled ? "enabled" : "disabled")
            + ", area finished loading: " + (player.GetComponent<GameplaySaveMenu>() != null) + ")");
        Require(HudToast.Showing == "CAMO", "No NEW ABILITY toast for CAMO; showing: " + HudToast.Showing);
        Require(scanner != null, "The player has no Scanner");
        List<RoamingFish> fish = RoamingFish.All.Where(f => !f.lurk).ToList();
        List<RoamingFish> anglers = RoamingFish.All.Where(f => f.lurk).ToList();
        Require(fish.Count == 5, fish.Count + " roaming fish, not 5");
        Require(anglers.Count == 5, anglers.Count + " angler fish, not 5");
        Vector3[] posts = anglers.Select(a => a.transform.position).ToArray();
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
        // Meanwhile the anglers lurk: still at their posts, lures lit.
        for (int i = 0; i < anglers.Count; i++)
        {
            float drift = Vector3.Distance(posts[i], anglers[i].transform.position);
            Require(drift < 0.6f && anglers[i].State == RoamingFish.Mood.Patrol, anglers[i].name + " moved " + drift.ToString("0.0") + " m from its post (" + anglers[i].State + ")");
            Require(!Inside(anglers[i].transform.position, 0.6f), anglers[i].name + " is inside something at " + anglers[i].transform.position);
            Require(anglers[i].GetComponentInChildren<LureGlow>().Lit, anglers[i].name + "'s lure isn't lit");
        }

        // Sight: in plain view ahead of the south avenue fish, it notices, then chases.
        RoamingFish south = fish.First(f => f.name.Contains("South"));
        // Its view shows as a faint cone from its eyes, about 90 degrees wide, calm before it sees anything.
        var cone = south.GetComponent<FishSightCone>();
        Require(cone != null && cone.Cone != null && cone.Cone.gameObject.activeInHierarchy, "The south fish shows no sight cone");
        Require(south.FieldOfView <= 100f, "The south fish sees " + south.FieldOfView + " degrees round, not a narrow cone ahead");
        Require(!south.IsSuspicious && !south.IsHunting && cone.Shown.r < cone.Shown.b, "The calm fish's cone isn't its calm colour: " + cone.Shown);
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
        // While it closes in, its cone turns red.
        Color reddest = cone.Shown;
        yield return Until(() =>
        {
            if (cone.Shown.r - cone.Shown.g > reddest.r - reddest.g) reddest = cone.Shown;
            return south.Bites > 0;
        }, 10f, "The chasing fish never bit the robot");
        Require(reddest.r > 0.6f && reddest.g < 0.35f, "The hunting fish's cone didn't turn red: " + reddest);
        RoamingFish.Bit -= onBite;
        Debug.Log($"FISH_BITE: energy {before:0} -> {energy.CurrentEnergy:0}, knocked away at {knocked:0.0} m/s");
        Require(before - energy.CurrentEnergy >= 25f, "A bite only took " + (before - energy.CurrentEnergy).ToString("0") + " energy");
        Require(knocked >= 8f, "A bite only knocked the robot away at " + knocked.ToString("0.0") + " m/s");
        yield return Wait(0.15f);
        Capture("04 bitten");

        // Escape: once the robot is out of sight it searches, then goes back to patrolling.
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        yield return Until(() => !south.IsHunting, 8f, "The south fish kept hunting a robot it couldn't see");
        yield return Until(() => south.State == RoamingFish.Mood.Return || south.State == RoamingFish.Mood.Patrol, 15f,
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

        // Sonar and scanner: from the street outside the corner shop, a ping drops the cloak but doesn't find the data
        // case inside (the sonar is for fish); a scan does, and doesn't drop the cloak.
        BlueprintCache shop = caches.First(c => c.name.Contains("corner shop"));
        BlueprintCache roof = caches.First(c => c.name.Contains("roof"));
        Require(!shop.LooksLikeLure && roof.LooksLikeLure, "The corner shop should hold a data case and the roof a lure beacon");
        Require(caches.Count(c => c.LooksLikeLure) == 3, caches.Count(c => c.LooksLikeLure) + " lure beacons, not 3");
        Require(camo.Use(), "CAMO didn't switch on for the sonar check");
        Vector3 street = new Vector3(-48f, 1.6f, -52f);
        Teleport(street, shop.Centre);
        yield return Wait(0.6f);
        Require(sonar.Use(), "SONAR BLAST didn't ping");
        Require(!camo.IsOn && camo.LastBreak == "SONAR", "Pinging the sonar didn't drop the cloak");
        yield return Wait(Vector3.Distance(street, shop.transform.position) / 60f + 0.3f);
        Require(!WorldMarkerLayer.IsMarked(shop.Signal.transform) && !shop.IsRevealed, "The sonar found a blueprint cache; it should only find fish");
        Require(camo.Use() && camo.IsOn, "CAMO didn't switch back on for the scan");
        energy.RestoreSavedEnergy(energy.MaxEnergy);
        Require(scanner.Use(), "The SCANNER didn't sweep");
        yield return Wait(45f / 30f + 0.3f);
        Require(WorldMarkerLayer.IsMarked(shop.Signal.transform) && shop.IsRevealed, "The scan didn't pick up the corner shop's data case");
        Require(Vector3.Distance(street, roof.Signal.transform.position) > 45f && !WorldMarkerLayer.IsMarked(roof.Signal.transform), "A cache out of the scan's range was picked up");
        Require(camo.IsOn, "Scanning dropped the cloak");
        camo.SetOn(false);
        Capture("06 scan finds a signal");

        // A lure or a beacon: near the alley's lure beacon a scan marks it and the angler lurking nearby the same way;
        // a sonar ping then marks only the angler, as a fish.
        BlueprintCache alley = caches.First(c => c.name.Contains("alley"));
        RoamingFish alleyAngler = anglers.First(a => a.name.Contains("alley"));
        ScanTarget alleyLure = alleyAngler.GetComponentInChildren<ScanTarget>();
        Vector3 lookout = ClearSpotNear(alley.transform.position + (alley.transform.position - alleyAngler.transform.position).normalized * 6f + Vector3.up * 2f, alleyAngler, 16f);
        Teleport(lookout, (alley.Signal.transform.position + alleyLure.transform.position) * 0.5f);
        energy.RestoreSavedEnergy(energy.MaxEnergy);
        yield return Wait(4.5f);
        Require(scanner.Use(), "The SCANNER didn't sweep near the alley");
        yield return Wait(45f / 30f + 0.3f);
        Require(WorldMarkerLayer.IsMarked(alley.Signal.transform) && WorldMarkerLayer.IsMarked(alleyLure.transform),
            "The scan didn't mark both the alley's beacon and the angler's lure (" + Vector3.Distance(lookout, alleyLure.transform.position).ToString("0") + " m to the lure)");
        Require(!alleyAngler.IsHunting, "The alley angler went for the robot " + Vector3.Distance(lookout, alleyAngler.Head).ToString("0") + " m away");
        Capture("15 scan - beacon or angler");
        Require(sonar.Use(), "SONAR BLAST didn't ping near the alley");
        yield return Wait(Vector3.Distance(lookout, alleyAngler.transform.position) / 60f + 0.3f);
        Require(WorldMarkerLayer.IsMarked(alleyAngler.transform), "The sonar didn't mark the angler as a fish");
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        yield return Wait(1f);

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

        // An angler: from afar in the dark only its light shows; up close it strikes fast, jaw open, and bites; once the
        // robot is gone it swims back to its post.
        RoamingFish angler = anglers.First(a => a.name.Contains("central"));
        Transform lure = angler.GetComponentInChildren<LureGlow>().transform;
        Vector3 ahead = Vector3.ProjectOnPlane(angler.transform.forward, Vector3.up).normalized;
        CaptureFrom("13 angler lure in the dark", lure.position + ahead * 30f + Vector3.up, lure.position);
        energy.RestoreSavedEnergy(energy.MaxEnergy);
        float approached = Time.time;
        Teleport(InFront(angler, 7f, 0f), angler.Head);
        yield return Until(() => angler.IsHunting, 1f, "The angler didn't go for the robot 7 m in front of it");
        float struck = Time.time - approached;
        var mouth = angler.GetComponent<AnglerLook>();
        yield return Until(() => mouth.Gape > 20f, 1.5f, "The angler's jaw didn't open as it struck");
        Capture("14 angler strikes");
        int anglerBites = angler.Bites;
        float strikeEnds = Time.time + 3f;
        while (angler.Bites == anglerBites)
        {
            Require(Time.time < strikeEnds, $"The angler never bit the robot: it is {angler.State} at {angler.transform.position}, "
                + $"head {Vector3.Distance(angler.Head, energy.transform.position):0.0} m from the robot at {energy.transform.position}");
            yield return null;
        }
        Debug.Log($"ANGLER_STRIKE: after the robot came close, hunting in {struck:0.00} s, bit in {Time.time - approached:0.00} s");
        Teleport(new Vector3(0f, 1.4f, -168f), new Vector3(0f, 3f, -100f));
        energy.RestoreSavedEnergy(energy.MaxEnergy);
        yield return Until(() => angler.State == RoamingFish.Mood.Patrol && Vector3.Distance(angler.transform.position, angler.PostPosition) < 2f, 25f,
            "The angler didn't go back to its post (it is " + angler.State + ")");

        // Close up, with a light, to check the models: the angler side on, a lure beacon and a data case.
        angler.enabled = false;
        angler.transform.rotation = Quaternion.LookRotation(ahead);
        yield return Wait(0.2f);
        CaptureLit("16 angler model", angler.transform.position + angler.transform.right * 7f + Vector3.up * 0.5f, angler.transform.position);
        angler.enabled = true;
        BlueprintCache fountain = caches.First(c => c.name.Contains("fountain"));
        CaptureLit("17 lure beacon", fountain.transform.position + fountain.transform.right * 2.6f + Vector3.up * 1.2f, fountain.transform.position + Vector3.up * 0.8f);
        BlueprintCache transit = caches.First(c => c.name.Contains("transit"));
        CaptureLit("18 data case", transit.transform.position + transit.transform.forward * 2f + transit.transform.right * 0.8f + Vector3.up * 1.2f, transit.transform.position + Vector3.up * 0.2f);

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
        Require(!glow.Lamp.enabled, "The robot's own light stayed on after SIGNAL LOST");
        Capture("10 signal lost");

        // The glowing materials keep their emission (without the keyword the eyes and screens render black).
        foreach (Renderer part in plaza.GetComponentsInChildren<Renderer>())
            if (part.name.StartsWith("Eye"))
                Require(part.sharedMaterial.IsKeywordEnabled("_EMISSION"), "The fish's eyes lost their emission");
        foreach (BlueprintCache cache in caches)
            foreach (Renderer part in cache.GetComponentsInChildren<Renderer>())
                foreach (Material material in part.sharedMaterials)
                    if (material != null && (material.name == "Case screen" || material.name == "Lure bulb"))
                        Require(material.IsKeywordEnabled("_EMISSION"), material.name + " lost its emission");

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

    /// <summary>A clear spot for the robot near the point, at least the given distance from the fish's head.</summary>
    static Vector3 ClearSpotNear(Vector3 point, RoamingFish keepAwayFrom, float distance)
    {
        for (int i = 0; i < 300; i++)
        {
            float angle = i * 2.4f, radius = Mathf.Sqrt(i) * 0.7f;
            Vector3 spot = point + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            spot.y = Mathf.Max(spot.y, 1.5f);
            if (Vector3.Distance(spot, keepAwayFrom.Head) < distance) continue;
            if (!Physics.CheckCapsule(spot + Vector3.up * 0.45f, spot + Vector3.up * 1.35f, 0.5f, ~0, QueryTriggerInteraction.Ignore)) return spot;
        }
        throw new Exception("No clear spot near " + point);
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

    /// <summary>As CaptureFrom, with a bright light beside the camera, to see a model the dark would hide.</summary>
    static void CaptureLit(string name, Vector3 position, Vector3 lookAt)
    {
        var lamp = new GameObject("Still light").AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.range = 30f;
        lamp.intensity = 8f;
        lamp.transform.position = position + Vector3.up * 2f;
        CaptureFrom(name, position, lookAt);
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
