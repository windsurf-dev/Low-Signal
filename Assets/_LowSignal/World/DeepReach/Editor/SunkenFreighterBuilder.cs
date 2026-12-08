using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Level 2, The Sunken Freighter (from the design doc): turns Deep Reach's wreck, the MERIDIAN, into the level. Run it
/// from Low Signal/Level 2/Build Sunken Freighter level, or in batch with -executeMethod SunkenFreighterBuilder.BuildBatch.
/// It can be run again: it replaces what it built before. Run it after the wreck builders (DeepReachCargoShip,
/// DeepReachHullRepair), since it hides some of their pieces (the solid deckhouse, the stern deck) and builds over them.
///
/// The route, all in the stern half of the wreck:
///  1. Crash site: where the cave opens into the basin. Checkpoint 1 and a recharge station; the internal system scans
///     the wreck and says what it found (FreighterObjectives).
///  2. Cargo hold (the stern's forward hold, under the open hatch): rows of containers, one of them (code A) found with
///     the SCANNER; a fish patrols the hold, and never leaves it. A recharge station.
///  3. Crew quarters (the hollowed lower deckhouse, door on its forward face): three light boxes to charge with the LIGHT
///     in the order painted beside them (1, 2 and 3 stripes); the right order opens the locker with code B.
///  4. Back down to the cargo hold: checkpoint 2 at the engine room door.
///  5. Engine room (aft, below deck): dark, lit by emergency lamps (the LIGHT works), a fish patrolling round the engine, the
///     access panel for the captain's door, and a cracked vent grate (BOOST through it).
///  6. Vents: up a shaft into a maze of ducts in the upper deckhouse, and up again.
///  7. The captain's door, in the wheelhouse: checkpoint 3 in front of it; it opens once the code is entered.
///  8. Captain's deck (the bridge): the data entry, then BOOST out through the cracked front window to the level exit,
///     where a cutscene (ExitCutscene) sends the robot off toward the Underwater City and fades to it.
/// All positions are in the stern's own space (it's scaled 1.5 by the wreck); its deck is at y 9.8-10.4, keel floor y 1.
/// </summary>
public static class SunkenFreighterBuilder
{
    const string ScenePath = "Assets/_LowSignal/Scenes/DeepReach.unity";
    const string Folder = "Assets/_LowSignal/World/DeepReach/Freighter";
    const string ShipMaterials = "Assets/_LowSignal/World/DeepReach/CargoShip/Materials";
    const string PlayerPrefab = "Assets/_LowSignal/Characters/Robot/Player.prefab";
    const string FishPrefab = "Assets/_LowSignal/Characters/Arapaima/Roaming fish.prefab";
    const string PulseMaterial = "Assets/_LowSignal/Characters/Robot/Effects/SonarPulse.mat";
    const string ShipName = "05 - Cargo wreck - MERIDIAN";
    const string InteriorName = "Freighter interior (level 2)";
    public const string LevelName = "08 - Sunken Freighter level";
    const float WreckScale = 1.5f;

    // The stern's hull: half-width at deck level at each station; the sides narrow to 0.85 of it at y 4 and 0.65 at the floor.
    static readonly float[] HullXs = { -67f, -59f, -40f, -20f, -8f };
    static readonly float[] HullWs = { 10f, 15f, 16f, 16f, 15f };

    // Openings shared by several floors: (x range, z range).
    static readonly Rect VentHole = Rect.MinMaxRect(-60.6f, -3.3f, -58.2f, -0.9f);
    static readonly Rect ExitHole = Rect.MinMaxRect(-57.8f, 7.8f, -55.8f, 9.9f);

    // The vent maze: 6 x 6 cells over the upper deckhouse; the shaft from below opens into cell (0,1), the way up is in (1,5).
    const float MazeX0 = -60.7f, MazeX1 = -44.8f, MazeZ0 = -6.2f, MazeZ1 = 10.2f, MazeFloor = 17.4f, MazeTop = 20.2f;
    const int MazeCells = 6;
    static readonly (int, int)[] MazePath =
    {
        (0, 1), (1, 1), (2, 1), (2, 0), (3, 0), (4, 0), (5, 0), (5, 1), (5, 2), (4, 2), (3, 2), (3, 3), (4, 3), (5, 3),
        (5, 4), (5, 5), (4, 5), (3, 5), (3, 4), (2, 4), (1, 4), (1, 5),
    };
    static readonly ((int, int), (int, int))[] MazeDeadEnds =
    {
        ((0, 1), (0, 0)), ((0, 0), (1, 0)),
        ((1, 1), (1, 2)), ((1, 2), (2, 2)), ((2, 2), (2, 3)), ((2, 3), (1, 3)), ((1, 3), (0, 3)), ((0, 3), (0, 2)), ((0, 3), (0, 4)), ((0, 4), (0, 5)),
        ((4, 0), (4, 1)), ((4, 1), (3, 1)),
        ((4, 3), (4, 4)),
        ((3, 5), (2, 5)),
    };

    static Material hull, rust, silt, pale, glass, steel, green;
    static Material beaconGlow, faceGlow, paint, tabletGlow, crackedGlass, crackLines, emergencyLens, relicGlow, screenGlow, cabin;
    static Transform stern, bow;
    static GameObject exitObject;

    [MenuItem("Low Signal/Level 2/Build Sunken Freighter level")]
    public static void Build()
    {
        Directory.CreateDirectory(Folder + "/Materials");
        Directory.CreateDirectory(Folder + "/Meshes");
        Directory.CreateDirectory(Folder + "/Collision");
        AssetDatabase.Refresh();
        AddBoostToPlayerPrefab();

        var scene = EditorSceneManager.OpenScene(ScenePath);
        var ship = scene.GetRootGameObjects().Single(g => g.name == ShipName).transform;
        stern = ship.Find("01 - Stern and accommodation");
        bow = ship.Find("02 - Broken forward cargo hull");
        if (stern == null || bow == null) throw new Exception("The wreck's stern or bow is missing; run the cargo ship builders first.");
        LoadMaterials();

        // Replace what an earlier run built.
        var old = stern.Find(InteriorName);
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
        foreach (var root in scene.GetRootGameObjects().Where(g => g.name == LevelName)) UnityEngine.Object.DestroyImmediate(root);

        // Hide the solid pieces the interiors replace (kept, so the wreck builders still find them).
        var tower = stern.Find("Accommodation tower");
        foreach (string name in new[] { "Lower house", "Upper house", "Wheelhouse" }) Hide(tower, name);
        Hide(stern, "Stern fitted deck");
        foreach (Transform t in stern.Cast<Transform>().Where(t => t.name == "Ribbed freight container")) t.gameObject.SetActive(false);
        foreach (Transform t in tower.Cast<Transform>().Where(t => t.name == "Forward glazing" && Mathf.Abs(t.localPosition.z) < 0.5f)) t.gameObject.SetActive(false);

        var interior = Group(InteriorName, stern, Vector3.zero);
        SternDeck(interior);
        CargoHold(interior);
        CrewQuarters(interior);
        EngineRoom(interior);
        VentMaze(interior);
        Wheelhouse(interior);

        var level = new GameObject(LevelName).transform;
        var objectives = new GameObject("Level objectives").AddComponent<FreighterObjectives>();
        objectives.transform.SetParent(level, false);
        var unlock = new GameObject("BOOST unlocks on arrival").AddComponent<AbilityUnlockOnArrival>();
        unlock.transform.SetParent(level, false);
        Set(unlock, ("ability", AbilityId.Boost), ("hint", "Hold TAB to equip. A burst of speed that smashes cracked plating"));
        CrashSite(scene, level);
        Fish(level);
        SetUpPlayer(scene);
        ThickenWalls(ship);

        Physics.SyncTransforms();
        CityHeading(exitObject);
        Validate(interior);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("SUNKEN_FREIGHTER_PASS: crash site, cargo hold, crew quarters, engine room, vent maze, captain's deck and exit built; route clear for the robot.");
    }

    public static void BuildBatch()
    {
        try { Build(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    // ---------- The rooms ----------

    /// <summary>The stern's deck, as the hull builder makes it, with the vent shaft cut through it as well as the hatch.</summary>
    static void SternDeck(Transform parent)
    {
        var holes = new[] { new Vector4(-31f, -9f, -9.5f, 9.5f), new Vector4(VentHole.xMin, VentHole.xMax, VentHole.yMin, VentHole.yMax) };
        var cuts = HullXs.Concat(holes.SelectMany(h => new[] { h.x, h.y })).Distinct().OrderBy(x => x).ToArray();
        var deck = new MeshBuilder();
        void Strip(float a, float b, float za, float zb, float Za, float Zb)
        {
            deck.Quad(V(a, 10.4f, za), V(a, 10.4f, Za), V(b, 10.4f, Zb), V(b, 10.4f, zb), Vector3.up);
            deck.Quad(V(a, 9.8f, za), V(b, 9.8f, zb), V(b, 9.8f, Zb), V(a, 9.8f, Za), Vector3.down);
        }
        for (int i = 1; i < cuts.Length; i++)
        {
            float a = cuts[i - 1], b = cuts[i], wa = DeckWidth(a), wb = DeckWidth(b), mid = (a + b) * 0.5f;
            var open = holes.Where(h => mid > h.x && mid < h.y).ToArray();
            if (open.Length == 0) { Strip(a, b, -wa, -wb, wa, wb); continue; }
            var h = open[0];
            Strip(a, b, -wa, -wb, h.z, h.z);
            Strip(a, b, h.w, h.w, wa, wb);
            deck.Quad(V(a, 9.8f, h.z), V(a, 10.4f, h.z), V(b, 10.4f, h.z), V(b, 9.8f, h.z), Vector3.forward);
            deck.Quad(V(a, 9.8f, h.w), V(a, 10.4f, h.w), V(b, 10.4f, h.w), V(b, 9.8f, h.w), Vector3.back);
        }
        foreach (var h in holes)
        {
            deck.Quad(V(h.x, 9.8f, h.z), V(h.x, 10.4f, h.z), V(h.x, 10.4f, h.w), V(h.x, 9.8f, h.w), Vector3.right);
            deck.Quad(V(h.y, 9.8f, h.z), V(h.y, 10.4f, h.z), V(h.y, 10.4f, h.w), V(h.y, 9.8f, h.w), Vector3.left);
        }
        deck.Save("Stern deck with vent shaft", parent, silt, false);
    }

    static void CargoHold(Transform interior)
    {
        var hold = Group("Cargo hold", interior, Vector3.zero);
        // Fakes in two rows either side of the aisle, two of them stacked; the real one has its doors to the break.
        Container(hold, V(-27.5f, 1f, -6.5f), 0f, rust);
        Container(hold, V(-27.5f, 3.67f, -6.5f), 3f, green);
        Container(hold, V(-27.5f, 1f, 6.5f), 0f, green);
        Container(hold, V(-18.5f, 1f, 6.5f), 0f, hull);
        Container(hold, V(-18.5f, 3.67f, 6.5f), -4f, rust);
        RealContainer(hold, V(-18.5f, 1f, -6.5f));

        // The bulkhead to the engine room, following the hull's section, with a doorway in the middle.
        var bulkhead = Group("Engine room bulkhead", hold, Vector3.zero);
        float W = DeckWidth(-32f);
        float Side(float y) => (y <= 4f ? Mathf.Lerp(0.65f, 0.85f, (y - 1f) / 3f) : Mathf.Lerp(0.85f, 1f, (y - 4f) / 6.4f)) * W * 0.99f - 0.03f;
        Prism("Bulkhead port", bulkhead, new[] { new Vector2(-Side(1f), 1f), new Vector2(-2f, 1f), new Vector2(-2f, 9.8f), new Vector2(-Side(9.8f), 9.8f), new Vector2(-Side(4f), 4f) }, -32.3f, -32f, steel);
        Prism("Bulkhead starboard", bulkhead, new[] { new Vector2(2f, 1f), new Vector2(Side(1f), 1f), new Vector2(Side(4f), 4f), new Vector2(Side(9.8f), 9.8f), new Vector2(2f, 9.8f) }, -32.3f, -32f, steel);
        Prism("Bulkhead over the door", bulkhead, new[] { new Vector2(-2f, 4.6f), new Vector2(2f, 4.6f), new Vector2(2f, 9.8f), new Vector2(-2f, 9.8f) }, -32.3f, -32f, steel);
        Block("Door frame port", bulkhead, V(-32f, 1f, -2.3f), V(-31.85f, 4.9f, -2f), rust);
        Block("Door frame starboard", bulkhead, V(-32f, 1f, 2f), V(-31.85f, 4.9f, 2.3f), rust);
        Block("Door frame header", bulkhead, V(-32f, 4.6f, -2.3f), V(-31.85f, 4.9f, 2.3f), rust);
        Block("Warning lamp lens", bulkhead, V(-31.85f, 5.15f, -0.25f), V(-31.75f, 5.45f, 0.25f), emergencyLens, false);
        Lamp("Warning lamp", bulkhead, V(-31.4f, 5.3f, 0f), new Color(1f, 0.25f, 0.2f), 1.2f, 6f);
        Lamp("Hold work lamp", hold, V(-30.6f, 7.8f, 0f), new Color(1f, 0.72f, 0.42f), 3f, 13f);

        Recharge("Recharge station (cargo hold)", hold, V(-30.6f, 1f, -3.4f));
        CheckpointAt("Checkpoint 2 - engine room door", hold, V(-30.6f, 1f, 3.4f), 2, "CARGO HOLD", V(1.1f, 3.5f, -3.4f), V(4.5f, 7f, 7.5f));
    }

    static void CrewQuarters(Transform interior)
    {
        var crew = Group("Crew quarters", interior, Vector3.zero);
        Slab("Aft wall", crew, 0, -61f, -60.7f, -9f, 11f, 10.4f, 17.1f, pale);
        Slab("Front wall", crew, 0, -37.3f, -37f, -9f, 11f, 10.4f, 17.1f, pale, Rect.MinMaxRect(-1.5f, 10.4f, 1.5f, 13.4f));
        Slab("Port wall", crew, 2, -9f, -8.7f, -60.7f, -37.3f, 10.4f, 17.1f, pale);
        Slab("Starboard wall", crew, 2, 10.7f, 11f, -60.7f, -37.3f, 10.4f, 17.1f, pale);
        Slab("Ceiling", crew, 1, 17.1f, 17.4f, -61f, -37f, -9f, 11f, pale, VentHole);
        Block("Door frame port", crew, V(-37f, 10.4f, -1.8f), V(-36.85f, 13.7f, -1.5f), rust);
        Block("Door frame starboard", crew, V(-37f, 10.4f, 1.5f), V(-36.85f, 13.7f, 1.8f), rust);
        Block("Door frame header", crew, V(-37f, 13.4f, -1.8f), V(-36.85f, 13.7f, 1.8f), rust);
        Lamp("Door lamp", crew, V(-36.5f, 14.2f, 0f), new Color(1f, 0.75f, 0.45f), 1.5f, 6f);

        // A partition: the mess forward, bunks aft.
        Slab("Bunk room partition", crew, 0, -50.15f, -49.85f, -8.7f, 5f, 10.4f, 17.1f, cabin);
        // The vent trunk from the engine room passes up through the aft corner, sealed off.
        Block("Vent trunk front", crew, V(-58.2f, 10.4f, -3.6f), V(-57.9f, 17.1f, -0.6f), steel);
        Block("Vent trunk port", crew, V(-60.7f, 10.4f, -3.6f), V(-57.9f, 17.1f, -3.3f), steel);
        Block("Vent trunk starboard", crew, V(-60.7f, 10.4f, -0.9f), V(-57.9f, 17.1f, -0.6f), steel);

        // Mess: a table and benches.
        Block("Mess table", crew, V(-45f, 11.5f, 2f), V(-41f, 11.7f, 5f), rust);
        foreach (float x in new[] { -44.7f, -41.3f }) foreach (float z in new[] { 2.3f, 4.7f }) Block("Table leg", crew, V(x - 0.1f, 10.4f, z - 0.1f), V(x + 0.1f, 11.5f, z + 0.1f), steel);
        Block("Bench", crew, V(-45f, 10.4f, 0.9f), V(-41f, 10.9f, 1.4f), steel);
        Block("Bench", crew, V(-45f, 10.4f, 5.6f), V(-41f, 10.9f, 6.1f), steel);
        // Bunks.
        foreach (var (x0, x1, z0, z1) in new[] { (-56f, -51.5f, -8.7f, -7f), (-60.4f, -56.4f, 9f, 10.7f) })
        {
            Block("Bunk", crew, V(x0, 11f, z0), V(x1, 11.2f, z1), rust);
            Block("Bunk", crew, V(x0, 12.9f, z0), V(x1, 13.1f, z1), rust);
            Block("Mattress", crew, V(x0 + 0.1f, 11.2f, z0 + 0.1f), V(x1 - 0.1f, 11.45f, z1 - 0.1f), cabin, false);
            Block("Mattress", crew, V(x0 + 0.1f, 13.1f, z0 + 0.1f), V(x1 - 0.1f, 13.35f, z1 - 0.1f), cabin, false);
            foreach (float x in new[] { x0, x1 - 0.15f }) Block("Bunk post", crew, V(x, 10.4f, z0), V(x + 0.15f, 14f, z0 + 0.15f), steel);
        }
        Lamp("Bunk room glow", crew, V(-55f, 16.6f, 3f), new Color(0.35f, 0.55f, 0.65f), 0.5f, 7f);

        // The light boxes: number 3 is the first seen, number 1 is round in the bunk room.
        var third = LightBoxAt(crew, 3, V(-44f, 13.6f, -8.45f), 0f);
        var first = LightBoxAt(crew, 1, V(-53f, 13.6f, 10.45f), 180f);
        var second = LightBoxAt(crew, 2, V(-37.55f, 13.6f, 7f), -90f);
        Locker(crew, new[] { first, second, third });
    }

    static void EngineRoom(Transform interior)
    {
        var engine = Group("Engine room", interior, Vector3.zero);
        Block("Main engine", engine, V(-54f, 1f, -3.2f), V(-40f, 5.2f, 3.2f), rust);
        for (int i = 0; i < 6; i++) Rod("Cylinder head", engine, V(-52f + i * 2.2f, 5.2f, 0f), V(-52f + i * 2.2f, 6.4f, 0f), 0.55f, steel, true);
        Rod("Exhaust uptake", engine, V(-42f, 5.2f, 0f), V(-42f, 9.8f, 0f), 0.5f, steel, true);
        Block("Generator", engine, V(-50f, 1f, -9.4f), V(-46f, 3.4f, -7.4f), hull);
        Block("Generator", engine, V(-38f, 1f, 7f), V(-34.5f, 3f, 9f), hull);
        foreach (int s in new[] { -1, 1 }) Rod("Fuel line", engine, V(-62f, 8.6f, s * 9.5f), V(-34f, 8.6f, s * 11f), 0.18f, rust, false);

        // The access panel for the captain's door.
        var panel = Group("Access panel - captain's door", engine, V(-45f, 1f, 9.1f));
        Block("Console", panel, V(-0.6f, 0f, -0.5f), V(0.6f, 2.2f, 0.5f), steel);
        var screen = Block("Screen", panel, V(-0.45f, 1.4f, -0.56f), V(0.45f, 2f, -0.5f), screenGlow, false);
        var screenLight = Lamp("Screen light", panel, V(0f, 1.9f, -1.2f), new Color(1f, 0.3f, 0.36f), 1.2f, 4f);
        var codePanel = panel.gameObject.AddComponent<CodePanel>();
        Set(codePanel, ("screen", screen.GetComponent<Renderer>()), ("screenLight", screenLight), ("reach", 4.5f), ("focusOffset", V(0f, 1.7f, -0.7f)));

        // The cracked vent grate (BOOST through it) and the duct housing behind it, under the shaft.
        var housing = Group("Vent intake", engine, Vector3.zero);
        Block("Housing back", housing, V(-60.9f, 6.3f, -3.6f), V(-60.6f, 9.8f, -0.6f), steel);
        Block("Housing port", housing, V(-60.9f, 6.3f, -3.9f), V(-58f, 9.8f, -3.3f), steel);
        Block("Housing starboard", housing, V(-60.9f, 6.3f, -0.9f), V(-58f, 9.8f, -0.3f), steel);
        Block("Housing floor", housing, V(-60.9f, 6.3f, -3.6f), V(-58f, 6.6f, -0.6f), steel);
        var grate = Group("Cracked vent grate", housing, V(-57.9f, 8.05f, -2.1f));
        var plate = Cube("Grate", grate, Vector3.zero, V(0.2f, 3.5f, 3f), steel, true, false);
        for (int i = 0; i < 6; i++) Cube("Grate bar", grate, V(0.13f, 0f, -1.25f + i * 0.5f), V(0.08f, 3.4f, 0.12f), rust, false, false);
        Cube("Crack", grate, V(0.12f, 0.4f, 0.3f), V(0.03f, 1.6f, 0.05f), crackLines, false, false).transform.localRotation = Quaternion.Euler(28f, 0f, 0f);
        Cube("Crack", grate, V(0.12f, -0.5f, -0.4f), V(0.03f, 1.2f, 0.05f), crackLines, false, false).transform.localRotation = Quaternion.Euler(-35f, 0f, 0f);
        var smash = grate.gameObject.AddComponent<Breakpoint>();
        Set(smash, ("id", "vent-hatch"), ("glass", false), ("debrisMaterial", steel));

        // Emergency lighting only: the LIGHT is out in here.
        foreach (var p in new[] { V(-34.5f, 8.8f, -5f), V(-47f, 9.2f, 7f), V(-62f, 8f, 5f) })
        {
            Block("Emergency lamp lens", engine, p + V(-0.2f, 0.25f, -0.2f), p + V(0.2f, 0.45f, 0.2f), emergencyLens, false);
            Lamp("Emergency lamp", engine, p, new Color(1f, 0.18f, 0.12f), 0.6f, 6f);
        }
        var rumble = Group("Engine room rumble", engine, V(-47f, 4f, 0f)).gameObject.AddComponent<SoundEmitter>();
        Set(rumble, ("sound", SoundId.EngineRoomRumble), ("volume", 1f));

        // The blackout: boxes following the hull's taper, aft of the bulkhead.
        var zone = Group("Blackout zone", engine, Vector3.zero).gameObject;
        foreach (var (x0, x1, width) in new[] { (-67f, -63f, 10f), (-63f, -59f, 12.5f), (-59f, -32.3f, 15f) })
        {
            AddBox(zone, V(x0, 1f, -0.65f * width), V(x1, 4f, 0.65f * width));
            AddBox(zone, V(x0, 4f, -0.85f * width), V(x1, 9.8f, 0.85f * width));
        }
        // Dark, but the LIGHT works: it shows the way, and the fish further off.
        Set(zone.AddComponent<BlackoutZone>(), ("lightOut", false));
        // Coming down here before the whole code is known (crew quarters skipped, say) says what to do first.
        Set(zone.AddComponent<AreaWarning>(), ("areaName", "The engine room"),
            ("requiredFlags", new[] { FreighterFlags.FragmentA, FreighterFlags.FragmentB }));
    }

    static void VentMaze(Transform interior)
    {
        var vents = Group("Vent maze", interior, Vector3.zero);
        // The upper deckhouse's shell.
        Block("Upper house aft wall", vents, V(-61.5f, 17.4f, -6.5f), V(-61.2f, 22.1f, 10.5f), pale);
        Block("Upper house front wall", vents, V(-44.8f, 17.4f, -6.5f), V(-44.5f, 22.1f, 10.5f), pale);
        Block("Upper house port wall", vents, V(-61.2f, 17.4f, -6.5f), V(-44.8f, 22.1f, -6.2f), pale);
        Block("Upper house starboard wall", vents, V(-61.2f, 17.4f, 10.2f), V(-44.8f, 22.1f, 10.5f), pale);
        Block("Upper house overhang floor", vents, V(-61.5f, 17.1f, -6.5f), V(-61f, 17.4f, 10.5f), pale);
        Slab("Upper house roof", vents, 1, 22.1f, 22.4f, -61.5f, -44.5f, -6.5f, 10.5f, pale, ExitHole);
        // The ducts: a low ceiling over the maze, its aft wall, and the shaft up to the wheelhouse.
        Block("Maze aft wall", vents, V(-61f, MazeFloor, -6.2f), V(MazeX0, MazeTop, 10.2f), steel);
        Slab("Duct ceiling", vents, 1, MazeTop, MazeTop + 0.3f, -61f, MazeX1, MazeZ0, MazeZ1, steel, ExitHole);
        Block("Exit shaft aft", vents, V(ExitHole.xMin - 0.3f, MazeTop + 0.3f, ExitHole.yMin - 0.3f), V(ExitHole.xMin, 22.1f, MazeZ1), steel);
        Block("Exit shaft front", vents, V(ExitHole.xMax, MazeTop + 0.3f, ExitHole.yMin - 0.3f), V(ExitHole.xMax + 0.3f, 22.1f, MazeZ1), steel);
        Block("Exit shaft port", vents, V(ExitHole.xMin, MazeTop + 0.3f, ExitHole.yMin - 0.3f), V(ExitHole.xMax, 22.1f, ExitHole.yMin), steel);
        Block("Exit shaft starboard", vents, V(ExitHole.xMin, MazeTop + 0.3f, ExitHole.yMax), V(ExitHole.xMax, 22.1f, MazeZ1), steel);

        var open = new HashSet<(int, int, int, int)>();
        void Join((int, int) a, (int, int) b) { open.Add((a.Item1, a.Item2, b.Item1, b.Item2)); open.Add((b.Item1, b.Item2, a.Item1, a.Item2)); }
        for (int i = 1; i < MazePath.Length; i++) Join(MazePath[i - 1], MazePath[i]);
        foreach (var (a, b) in MazeDeadEnds) Join(a, b);
        float cw = (MazeX1 - MazeX0) / MazeCells, ch = (MazeZ1 - MazeZ0) / MazeCells, t = 0.15f;
        for (int i = 0; i < MazeCells; i++)
            for (int j = 0; j < MazeCells; j++)
            {
                if (i + 1 < MazeCells && !open.Contains((i, j, i + 1, j)))
                {
                    float x = MazeX0 + (i + 1) * cw;
                    Block("Duct wall", vents, V(x - t, MazeFloor, MazeZ0 + j * ch - t), V(x + t, MazeTop, MazeZ0 + (j + 1) * ch + t), steel);
                }
                if (j + 1 < MazeCells && !open.Contains((i, j, i, j + 1)))
                {
                    float z = MazeZ0 + (j + 1) * ch;
                    Block("Duct wall", vents, V(MazeX0 + i * cw - t, MazeFloor, z - t), V(MazeX0 + (i + 1) * cw + t, MazeTop, z + t), steel);
                }
            }
        // A faint glow comes down the way out.
        Lamp("Light from above", vents, MazeCell(1, 5) + V(0f, 1.6f, 0f), new Color(0.45f, 0.7f, 0.85f), 0.6f, 6f);
        // The maze leads only to the captain's door, so getting in before the code is entered says what to do first.
        var early = Group("Too early warning", vents, Vector3.zero).gameObject;
        AddBox(early, V(MazeX0, MazeFloor, MazeZ0), V(MazeX1, MazeTop, MazeZ1));
        Set(early.AddComponent<AreaWarning>(), ("areaName", "The vents"), ("requiredFlags", new[] { FreighterFlags.DoorUnlocked }));
    }

    static void Wheelhouse(Transform interior)
    {
        var deck = Group("Captain's deck", interior, Vector3.zero);
        Slab("Wheelhouse floor", deck, 1, 22.4f, 22.7f, -60f, -40f, -10.5f, 10.5f, silt, ExitHole);
        Block("Aft wall", deck, V(-60f, 22.7f, -10.5f), V(-59.7f, 27.4f, 10.5f), pale);
        Slab("Front wall", deck, 0, -40.3f, -40f, -10.5f, 10.5f, 22.7f, 27.4f, pale, Rect.MinMaxRect(-1.3f, 24.25f, 1.3f, 26.35f));
        Block("Port wall", deck, V(-59.7f, 22.7f, -10.5f), V(-40.3f, 27.4f, -10.2f), pale);
        Block("Starboard wall", deck, V(-59.7f, 22.7f, 10.2f), V(-40.3f, 27.4f, 10.5f), pale);
        Block("Exit shaft rim", deck, V(ExitHole.xMin - 0.15f, 22.7f, ExitHole.yMin - 0.15f), V(ExitHole.xMax + 0.15f, 22.85f, ExitHole.yMin), rust);

        // Vestibule, with checkpoint 3, then the captain's door.
        Slab("Captain's door wall", deck, 0, -55.15f, -54.85f, -10.2f, 10.2f, 22.7f, 27.4f, cabin, Rect.MinMaxRect(-1.5f, 22.7f, 1.5f, 25.7f));
        Block("Door frame", deck, V(-55.3f, 25.7f, -1.8f), V(-54.7f, 26f, 1.8f), rust);
        var door = Group("Captain's door", deck, V(-55f, 22.7f, 0f), 90f);
        var left = Group("Left leaf", door, Vector3.zero);
        var right = Group("Right leaf", door, Vector3.zero);
        Cube("Leaf", left, V(-0.75f, 1.5f, 0f), V(1.5f, 3f, 0.22f), rust, true, false);
        Cube("Leaf", right, V(0.75f, 1.5f, 0f), V(1.5f, 3f, 0.22f), rust, true, false);
        Cube("Captain's insignia", left, V(-0.2f, 2.2f, -0.13f), V(0.25f, 0.25f, 0.04f), paint, false, false);
        var doorLamp = Lamp("Door lamp", deck, V(-55.6f, 26.4f, 2.3f), new Color(1f, 0.3f, 0.36f), 1.5f, 6f);
        var captainDoor = door.gameObject.AddComponent<CaptainDoor>();
        Set(captainDoor, ("leftLeaf", left), ("rightLeaf", right), ("slide", 1.45f), ("lamp", doorLamp));
        Lamp("Vestibule light", deck, V(-57.5f, 26.8f, -4f), new Color(0.45f, 0.62f, 0.75f), 0.8f, 8f);
        CheckpointAt("Checkpoint 3 - captain's deck", deck, V(-59.1f, 22.7f, -8.5f), 3, "CAPTAIN'S DECK", V(1.75f, 2.2f, 8.5f), V(4.3f, 4.2f, 20.2f));

        // The bridge.
        foreach (int s in new[] { -1, 1 }) Block("Console", deck, V(-42f, 22.7f, s * 6.5f - 2.5f), V(-40.6f, 23.9f, s * 6.5f + 2.5f), steel);
        Block("Helm", deck, V(-43.5f, 22.7f, -0.6f), V(-42.7f, 24f, 0.6f), steel);
        Block("Captain's chair", deck, V(-49f, 22.7f, 3f), V(-48f, 23.4f, 4f), cabin);
        Block("Chair back", deck, V(-49.1f, 23.4f, 3f), V(-48.9f, 24.4f, 4f), cabin);
        Lamp("Bridge light", deck, V(-47f, 26.8f, 0f), new Color(0.45f, 0.65f, 0.8f), 1.2f, 12f);
        var piece = Group("Data entry", deck, V(-46f, 22.7f, 0f));
        Cube("Pedestal", piece, V(0f, 0.6f, 0f), V(0.9f, 1.2f, 0.9f), steel);
        var relic = Group("Relic", piece, V(0f, 1.75f, 0f));
        Cube("Relic core", relic, Vector3.zero, V(0.42f, 0.42f, 0.42f), relicGlow, false, false).transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
        Cube("Relic band", relic, Vector3.zero, V(0.7f, 0.06f, 0.7f), paint, false, false);
        var relicLight = Lamp("Relic glow", piece, V(0f, 1.8f, 0f), new Color(0.5f, 0.95f, 1f), 3f, 6f);
        var quest = piece.gameObject.AddComponent<QuestPiece>();
        Set(quest, ("itemName", "DATA ENTRY"), ("visual", relic.gameObject), ("glow", relicLight), ("reach", 4f), ("focusOffset", V(0f, 1.75f, 0f)));

        // The cracked front window: only gives way once the data entry is taken, so it can't be smashed in from outside.
        var window = Group("Cracked bridge window", deck, V(-40.1f, 25.3f, 0f));
        Cube("Glass", window, Vector3.zero, V(0.4f, 2.1f, 2.6f), crackedGlass, true, false);
        Cube("Crack", window, V(-0.21f, 0.2f, 0.3f), V(0.02f, 1.7f, 0.04f), crackLines, false, false).transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
        Cube("Crack", window, V(-0.21f, -0.3f, -0.5f), V(0.02f, 1.4f, 0.04f), crackLines, false, false).transform.localRotation = Quaternion.Euler(-50f, 0f, 0f);
        Cube("Crack", window, V(0.21f, 0f, 0f), V(0.02f, 1.9f, 0.04f), crackLines, false, false).transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
        var windowBreak = window.gameObject.AddComponent<Breakpoint>();
        Set(windowBreak, ("id", "bridge-window"), ("glass", true), ("debrisMaterial", crackedGlass), ("requiredFlag", FreighterFlags.QuestPiece));

        // Out through the window: the way on, with the cutscene that sends the robot off to the city (its heading is
        // placed once the whole wreck is built: CityHeading).
        var exit = Group("Level exit - to the Underwater City", deck, V(-38.4f, 25.3f, 0f)).gameObject;
        AddBox(exit, V(-1.3f, -1.7f, -2.5f), V(1.3f, 1.7f, 2.5f));
        var levelExit = exit.AddComponent<LevelExit>();
        Set(levelExit, ("destinationScene", "UnderwaterCity"), ("requiredFlag", FreighterFlags.QuestPiece),
            ("missingTitle", "NOT YET"), ("missingDetail", "Recover the data entry from the captain's deck first"));
        exit.AddComponent<ExitCutscene>();
        exitObject = exit;
    }

    /// <summary>
    /// Where the exit cutscene sends the robot: the first of a fan of ways from the bridge window (straight on and down,
    /// then turning out to either side) with 70 m of open water for a robot-sized sphere, which is more than it swims
    /// before the screen has gone black.
    /// </summary>
    static void CityHeading(GameObject exit)
    {
        Vector3 from = exit.GetComponent<Collider>().bounds.center;
        const float reach = 70f;
        foreach (float pitch in new[] { -15f, -25f, -5f })
        foreach (float yaw in new[] { 0f, 25f, -25f, 50f, -50f, 80f, -80f })
        {
            float p = pitch * Mathf.Deg2Rad, y = yaw * Mathf.Deg2Rad;
            Vector3 way = stern.TransformDirection(new Vector3(Mathf.Cos(p) * Mathf.Cos(y), Mathf.Sin(p), Mathf.Cos(p) * Mathf.Sin(y))).normalized;
            if (Physics.SphereCast(from, 1f, way, out _, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            var marker = new GameObject("Heading - the Underwater City").transform;
            marker.SetParent(exit.transform, false);
            marker.position = from + way * reach;
            Set(exit.GetComponent<ExitCutscene>(), ("heading", marker));
            Debug.Log($"SUNKEN_FREIGHTER: the exit cutscene heads {pitch:0}° down and {yaw:0}° round from straight ahead, clear for {reach:0} m.");
            return;
        }
        throw new Exception("No open water ahead of the bridge window for the exit cutscene's swim");
    }

    static void CrashSite(UnityEngine.SceneManagement.Scene scene, Transform level)
    {
        // Where the cave opens into the basin: the last point of its main passage.
        var cave = scene.GetRootGameObjects().Single(g => g.name == "01 - Winding entrance cave").transform;
        var main = cave.Find(DeepReachCaveDescent.RouteGroup + "/Main passage");
        if (main == null || main.childCount < 2) throw new Exception("The cave's main passage markers are missing.");
        Vector3 mouth = main.GetChild(main.childCount - 1).position, before = main.GetChild(main.childCount - 2).position;
        Vector3 ahead = Vector3.ProjectOnPlane(mouth - before, Vector3.up).normalized;
        Vector3 side = Vector3.Cross(Vector3.up, ahead);
        var site = new GameObject("Crash site").transform;
        site.SetParent(level, false);
        site.position = mouth;
        Vector3 Floor(Vector3 p) => Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out RaycastHit hit, 40f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : p;
        Physics.SyncTransforms();
        var beacon = Floor(mouth + ahead * 4f - side * 4f);
        CheckpointAt("Checkpoint 1 - crash site", site, site.InverseTransformPoint(beacon), 1, "CRASH SITE",
            site.InverseTransformPoint(mouth + ahead * 6f) - site.InverseTransformPoint(beacon) + V(0f, 1f, 0f), V(16f, 12f, 16f), 1f);
        Recharge("Recharge station (crash site)", site, site.InverseTransformPoint(Floor(mouth + ahead * 5f + side * 5f)), 1f);
    }

    static void Fish(Transform level)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FishPrefab);
        if (prefab == null) throw new Exception("Fish prefab missing: " + FishPrefab);
        // Each keeps to its own room: neither follows the robot out (up through the hatch, through the engine room door or
        // out of the break), and each ignores it once it's out.
        // Cargo hold: round the hold over the containers, from the engine room bulkhead to the break.
        var holdRoom = Room(level, "Cargo hold fish territory", V(-32f, -0.5f, -14f), V(-8.5f, 9.8f, 14f));
        var hold = Route(level, "Cargo hold fish route", stern.TransformPoint(V(-28.5f, 6.8f, -4f)), stern.TransformPoint(V(-12f, 6.8f, -4f)),
            stern.TransformPoint(V(-12f, 6.8f, 4f)), stern.TransformPoint(V(-28.5f, 6.8f, 4f)));
        PlaceFish(prefab, level, "Cargo hold fish", hold, holdRoom, true, 0, 0.6f);
        // Engine room: round the engine, both sides; it hears more than it sees in the dark.
        var engineRoom = Room(level, "Engine room fish territory", V(-66f, -0.5f, -14f), V(-32.3f, 9.8f, 14f));
        var engine = Route(level, "Engine room fish route", stern.TransformPoint(V(-35.5f, 5f, -7f)), stern.TransformPoint(V(-62f, 5f, -7f)),
            stern.TransformPoint(V(-62.5f, 5f, 6.5f)), stern.TransformPoint(V(-35.5f, 5f, 7f)));
        PlaceFish(prefab, level, "Engine room fish", engine, engineRoom, true, 2, 1f);
    }

    /// <summary>A fish's territory: a box between two corners in the stern's space, with no collider (RoamingFish.territory).</summary>
    static Transform Room(Transform level, string name, Vector3 min, Vector3 max)
    {
        var box = new GameObject(name).transform;
        box.SetParent(level, false);
        box.SetPositionAndRotation(stern.TransformPoint((min + max) * 0.5f), stern.rotation);
        box.localScale = Vector3.Scale(max - min, stern.lossyScale);
        return box;
    }

    static Transform Route(Transform level, string name, params Vector3[] points)
    {
        var route = new GameObject(name).transform;
        route.SetParent(level, false);
        for (int i = 0; i < points.Length; i++)
        {
            var point = new GameObject("Point " + (i + 1)).transform;
            point.SetParent(route, false);
            point.position = points[i];
        }
        return route;
    }

    static void PlaceFish(GameObject prefab, Transform level, string name, Transform route, Transform territory, bool loop, int start, float hearing)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, level.gameObject.scene);
        go.name = name;
        go.transform.SetParent(level, true);
        Vector3 at = route.GetChild(start).position, next = route.GetChild((start + 1) % route.childCount).position;
        go.transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.ProjectOnPlane(next - at, Vector3.up).normalized, Vector3.up));
        var fish = go.GetComponent<RoamingFish>();
        fish.route = route;
        fish.territory = territory;
        fish.loop = loop;
        fish.startPoint = (start + 1) % route.childCount;
        fish.hearsMovement = true;
        fish.lurk = false;
        // Close quarters in the dark: short sight, sharp ears, and it gives up once the robot is well away.
        Set(fish, ("patrolSpeed", 3f), ("investigateSpeed", 5f), ("chaseSpeed", 8.5f), ("lungeSpeed", 15f), ("sightRange", 7f),
            ("lightSightRange", 20f), ("closeRange", 3f), ("fieldOfView", 90f), ("hearingRange", 35f), ("noiseHearing", hearing),
            ("leashDistance", 40f), ("clearance", 1.6f), ("huntingClearance", 0.8f), ("biteEnergy", 30f), ("separation", 6f));
        EditorUtility.SetDirty(fish);
    }

    static void SetUpPlayer(UnityEngine.SceneManagement.Scene scene)
    {
        var player = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<UnderwaterSwimController>(true)).FirstOrDefault();
        if (player == null) throw new Exception("DeepReach has no player.");
        var scanner = player.GetComponent<Scanner>() ?? player.gameObject.AddComponent<Scanner>();
        var pulse = AssetDatabase.LoadAssetAtPath<Material>(PulseMaterial);
        if (pulse == null) throw new Exception("Scanner pulse material missing: " + PulseMaterial);
        Set(scanner, ("pulseMaterial", pulse), ("cooldown", 4f), ("energyCost", 20f), ("range", 45f), ("sweepSpeed", 30f));
        if (player.GetComponent<PowerFailure>() == null) player.gameObject.AddComponent<PowerFailure>();
        if (player.GetComponent<Boost>() == null) throw new Exception("The player prefab has no Boost.");
        EditorUtility.SetDirty(player.gameObject);
    }

    static void AddBoostToPlayerPrefab()
    {
        var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
        try
        {
            if (root.GetComponent<Boost>() != null) return;
            root.AddComponent<Boost>();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            Debug.Log("SUNKEN_FREIGHTER: added Boost to the player prefab.");
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ---------- Pieces ----------

    /// <summary>A freight container like the wreck's others: solid, ribbed, doors at its +x end.</summary>
    static Transform Container(Transform parent, Vector3 position, float yaw, Material material)
    {
        var t = Group("Freight container", parent, position, yaw);
        t.localScale = Vector3.one / WreckScale;
        Cube("Cargo body", t, V(0f, 2f, 0f), V(11f, 4f, 4.7f), material);
        Ribs(t, material);
        foreach (float x in new[] { -5.55f, 5.55f })
        {
            Cube("Door seam", t, V(x, 2f, 0f), V(0.08f, 3.8f, 0.07f), steel, false);
            foreach (float z in new[] { -1.2f, 1.2f }) Cube("Door locking bar", t, V(x, 2f, z), V(0.1f, 3.5f, 0.1f), rust, false);
        }
        return t;
    }

    static void Ribs(Transform t, Material material)
    {
        for (int i = 0; i < 12; i++) foreach (int s in new[] { -1, 1 }) Cube("Raised corrugation", t, V(-5f + i * 0.9f, 2f, s * 2.4f), V(0.12f, 3.8f, 0.12f), material, false);
    }

    /// <summary>The container with code fragment A: looks like the rest, but it's hollow, its doors open, and the SCANNER finds it.</summary>
    static void RealContainer(Transform parent, Vector3 position)
    {
        var t = Group("Freight container - code fragment A", parent, position);
        t.localScale = Vector3.one / WreckScale;
        Block("Floor", t, V(-5.5f, 0f, -2.35f), V(5.5f, 0.12f, 2.35f), rust);
        Block("Roof", t, V(-5.5f, 3.88f, -2.35f), V(5.5f, 4f, 2.35f), rust);
        Block("Side", t, V(-5.5f, 0f, -2.35f), V(5.5f, 4f, -2.23f), rust);
        Block("Side", t, V(-5.5f, 0f, 2.23f), V(5.5f, 4f, 2.35f), rust);
        Block("End", t, V(-5.5f, 0f, -2.35f), V(-5.38f, 4f, 2.35f), rust);
        Ribs(t, rust);
        Cube("Door seam", t, V(-5.55f, 2f, 0f), V(0.08f, 3.8f, 0.07f), steel, false);
        // Each door swings outwards about its hinge (CargoContainer turns the left one by -swing, the right by +swing).
        var leftDoor = Group("Left door", t, V(5.5f, 2f, 2.35f));
        Cube("Leaf", leftDoor, V(0.06f, 0f, -1.17f), V(0.12f, 3.9f, 2.32f), rust, true, false);
        Cube("Door locking bar", leftDoor, V(0.13f, 0f, -1.15f), V(0.1f, 3.5f, 0.1f), rust, false, false);
        var rightDoor = Group("Right door", t, V(5.5f, 2f, -2.35f));
        Cube("Leaf", rightDoor, V(0.06f, 0f, 1.17f), V(0.12f, 3.9f, 2.32f), rust, true, false);
        Cube("Door locking bar", rightDoor, V(0.13f, 0f, 1.15f), V(0.1f, 3.5f, 0.1f), rust, false, false);
        Cube("Crate", t, V(4f, 0.57f, 0f), V(0.8f, 0.9f, 0.8f), hull);
        var tablet = Group("Data tablet", t, V(4f, 1.05f, 0f));
        Cube("Screen", tablet, Vector3.zero, V(0.5f, 0.04f, 0.35f), tabletGlow, false, false);
        Lamp("Glow", tablet, V(0f, 0.4f, 0f), new Color(1f, 0.75f, 0.35f), 2.5f, 4f);
        tablet.gameObject.SetActive(false);
        var scan = t.gameObject.AddComponent<ScanTarget>();
        Set(scan, ("markerOffset", V(0f, 4.6f, 0f)));
        var container = t.gameObject.AddComponent<CargoContainer>();
        Set(container, ("leftDoor", leftDoor), ("rightDoor", rightDoor), ("tablet", tablet.gameObject), ("reach", 4.5f), ("focusOffset", V(6.2f, 2f, 0f)));
    }

    /// <summary>A light box on a wall, its face out along its local +z, with its order painted beside it in stripes.</summary>
    static LightBox LightBoxAt(Transform parent, int order, Vector3 position, float yaw)
    {
        var t = Group("Light box " + order, parent, position, yaw);
        Cube("Housing", t, Vector3.zero, V(0.9f, 0.9f, 0.4f), steel);
        var face = Cube("Face", t, V(0f, 0f, 0.21f), V(0.7f, 0.7f, 0.04f), faceGlow, false, false);
        Cube("Cable", t, V(0f, 0.9f, -0.15f), V(0.08f, 0.9f, 0.08f), rust, false);
        // Pale paint, only seen in the LIGHT's beam.
        for (int i = 0; i < order; i++) Cube("Painted stripe", t, V(0.8f + i * 0.24f, 0f, -0.235f), V(0.11f, 1.1f, 0.03f), paint, false);
        var lamp = Lamp("Lamp", t, V(0f, 0f, 0.9f), new Color(1f, 0.82f, 0.45f), 0f, 6f);
        lamp.enabled = false;
        var box = t.gameObject.AddComponent<LightBox>();
        Set(box, ("order", order), ("lamp", lamp), ("face", face.GetComponent<Renderer>()));
        return box;
    }

    static void Locker(Transform parent, LightBox[] boxes)
    {
        // Against the partition, facing forward (its local +z is the stern's +x).
        var t = Group("Crew locker - code fragment B", parent, V(-49.4f, 10.4f, -4f), 90f);
        Block("Back", t, V(-0.7f, 0f, -0.45f), V(0.7f, 2.6f, -0.4f), steel);
        Block("Side", t, V(-0.7f, 0f, -0.45f), V(-0.65f, 2.6f, 0.45f), steel);
        Block("Side", t, V(0.65f, 0f, -0.45f), V(0.7f, 2.6f, 0.45f), steel);
        Block("Top", t, V(-0.7f, 2.55f, -0.45f), V(0.7f, 2.6f, 0.45f), steel);
        Block("Bottom", t, V(-0.7f, 0f, -0.45f), V(0.7f, 0.1f, 0.45f), steel);
        Block("Shelf", t, V(-0.65f, 1.2f, -0.4f), V(0.65f, 1.24f, 0.4f), steel);
        var door = Group("Door", t, V(-0.7f, 0f, 0.45f));
        Cube("Door panel", door, V(0.7f, 1.3f, 0.025f), V(1.4f, 2.6f, 0.05f), hull, true, false);
        for (int i = 0; i < 4; i++) Cube("Vent slot", door, V(0.7f, 2.1f - i * 0.12f, 0.055f), V(0.6f, 0.04f, 0.02f), steel, false, false);
        Cube("Light box wiring", t, V(0f, 2.75f, -0.3f), V(1.2f, 0.06f, 0.06f), rust, false);
        var card = Group("Code card", t, V(0f, 1.3f, 0f));
        Cube("Card", card, Vector3.zero, V(0.4f, 0.04f, 0.3f), tabletGlow, false, false);
        Lamp("Glow", card, V(0f, 0.35f, 0.2f), new Color(1f, 0.75f, 0.35f), 1.5f, 3f);
        card.gameObject.SetActive(false);
        var status = Lamp("Status lamp", t, V(0f, 2.9f, 0.5f), new Color(1f, 0.3f, 0.36f), 1f, 3f);
        var locker = t.gameObject.AddComponent<CrewLocker>();
        Set(locker, ("boxes", boxes.Cast<UnityEngine.Object>().ToArray()), ("door", door), ("card", card.gameObject), ("statusLamp", status),
            ("reach", 4.5f), ("focusOffset", V(0f, 1.3f, 0.7f)));
    }

    static void Recharge(string name, Transform parent, Vector3 position, float scale = 1f / WreckScale)
    {
        var t = Group(name, parent, position);
        t.localScale = Vector3.one * scale;
        Cube("Base", t, V(0f, 0.15f, 0f), V(1.4f, 0.3f, 1.4f), steel);
        Cube("Column", t, V(0f, 0.9f, 0f), V(0.6f, 1.2f, 0.6f), rust);
        var ring = Cube("Charge ring", t, V(0f, 1.55f, 0f), V(1f, 0.12f, 1f), beaconGlow, false);
        var lamp = Lamp("Lamp", t, V(0f, 2f, 0f), new Color(0.25f, 0.85f, 1f), 2f, 6f);
        var station = t.gameObject.AddComponent<RechargeStation>();
        Set(station, ("lamp", lamp), ("glow", ring.GetComponent<Renderer>()), ("reach", 4f), ("focusOffset", V(0f, 1.5f, 0f)));
    }

    /// <summary>A checkpoint beacon at the position, with its trigger (centre relative to it, size) in the parent's units.</summary>
    static void CheckpointAt(string name, Transform parent, Vector3 position, int number, string place, Vector3 triggerCentre, Vector3 triggerSize, float scale = 1f / WreckScale)
    {
        var t = Group(name, parent, position);
        var trigger = t.gameObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = triggerCentre;
        trigger.size = triggerSize;
        var post = Group("Beacon", t, Vector3.zero);
        post.localScale = Vector3.one * scale;
        Rod("Post", post, V(0f, 0f, 0f), V(0f, 1.6f, 0f), 0.12f, steel, true);
        var cap = Cube("Beacon glow", post, V(0f, 1.75f, 0f), V(0.35f, 0.35f, 0.35f), beaconGlow, false);
        var light = Lamp("Beacon light", post, V(0f, 2.1f, 0f), new Color(1f, 0.72f, 0.2f), 2f, 7f);
        var checkpoint = t.gameObject.AddComponent<Checkpoint>();
        Set(checkpoint, ("number", number), ("count", 3), ("place", place), ("beacons", new UnityEngine.Object[] { light }),
            ("glows", new UnityEngine.Object[] { cap.GetComponent<Renderer>() }));
    }

    // ---------- Collision ----------

    /// <summary>
    /// The wreck's plating is single-sided: each hull panel is one quad facing one way, so from the side it faces away
    /// from, casts (a fish looking ahead) pass straight through it and contacts push the robot out through it. Every
    /// open mesh collider on the ship gets a collision-only copy of its mesh with a second, reversed layer of every
    /// triangle a short way behind it, so each surface is solid from both sides. What's drawn doesn't change.
    /// </summary>
    static void ThickenWalls(Transform ship)
    {
        int count = 0;
        foreach (var collider in ship.GetComponentsInChildren<MeshCollider>(true))
        {
            if (collider.convex) continue;
            var filter = collider.GetComponent<MeshFilter>();
            Mesh source = filter != null && filter.sharedMesh != null ? filter.sharedMesh : collider.sharedMesh;
            if (source == null || source.name.EndsWith(" (collision)")) continue;
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId))
                throw new Exception("'" + Path(collider.transform) + "' collides with a mesh that isn't saved as an asset.");
            Vector3 scaleOf = collider.transform.lossyScale;
            float thickness = WallThickness / Mathf.Max(0.01f, (Mathf.Abs(scaleOf.x) + Mathf.Abs(scaleOf.y) + Mathf.Abs(scaleOf.z)) / 3f);
            string name = new string(source.name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            string path = $"{Folder}/Collision/{name}-{guid.Substring(0, 8)}-{localId & 0xffffff:x}-{Mathf.RoundToInt(thickness * 1000f)}.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh, path); }
            Thicken(source, thickness, mesh);
            EditorUtility.SetDirty(mesh);
            collider.sharedMesh = null;
            collider.sharedMesh = mesh;
            count++;
        }
        Debug.Log("SUNKEN_FREIGHTER: " + count + " wreck mesh colliders made solid from both sides.");
    }

    /// <summary>World thickness of the reversed layer behind each wall, in metres.</summary>
    const float WallThickness = 0.2f;

    static void Thicken(Mesh source, float thickness, Mesh into)
    {
        Vector3[] v = source.vertices;
        var vertices = new List<Vector3>(v);
        var triangles = new List<int>();
        for (int sub = 0; sub < source.subMeshCount; sub++)
        {
            int[] t = source.GetTriangles(sub);
            triangles.AddRange(t);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) continue;
                Vector3 back = -n.normalized * thickness;
                int k = vertices.Count;
                // Behind the face, wound the other way, so it faces out of the back of the wall.
                vertices.Add(a + back);
                vertices.Add(c + back);
                vertices.Add(b + back);
                triangles.Add(k);
                triangles.Add(k + 1);
                triangles.Add(k + 2);
            }
        }
        into.Clear();
        into.name = source.name + " (collision)";
        into.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        into.SetVertices(vertices);
        into.SetTriangles(triangles, 0);
        into.RecalculateNormals();
        into.RecalculateBounds();
    }

    // ---------- Checks ----------

    /// <summary>Sweeps a robot-sized sphere along the whole route inside the wreck, breakable walls and doors aside.</summary>
    static void Validate(Transform interior)
    {
        var route = new List<Vector3>
        {
            V(-2f, 6f, 0f), V(-12f, 6f, 0f), V(-24f, 6f, 0f), V(-24f, 12f, 0f), V(-33f, 12f, 0f), V(-36f, 11.9f, 0f), V(-39f, 11.9f, 0f),
            V(-44f, 12.5f, 0f), V(-48f, 12.5f, 7.5f), V(-53f, 12.5f, 7.5f), V(-53f, 13.6f, 8.5f),
        };
        Sweep(route, "crew quarters");
        Sweep(new List<Vector3> { V(-44f, 12.5f, 0f), V(-47.5f, 11.8f, -4f) }, "locker");
        Sweep(new List<Vector3> { V(-44f, 12.5f, 0f), V(-44f, 13.6f, -7.6f) }, "light box 3");
        Sweep(new List<Vector3> { V(-44f, 12.5f, 0f), V(-38.5f, 13.6f, 7f) }, "light box 2");
        Sweep(new List<Vector3> { V(-24f, 12f, 0f), V(-24f, 6f, 0f), V(-29f, 3f, 0f), V(-32.15f, 2.8f, 0f), V(-35f, 3f, 0f), V(-38f, 6f, -6f), V(-52f, 7.6f, -6f), V(-56f, 7.8f, -2.1f) }, "engine room");
        Sweep(new List<Vector3> { V(-38f, 6f, -6f), V(-38f, 4f, 6.5f), V(-45f, 2.6f, 7.6f) }, "access panel");
        Sweep(new List<Vector3> { V(-14f, 4f, -4f), V(-12.5f, 3f, -6.5f) }, "code A container");
        var maze = new List<Vector3> { V(-56f, 7.8f, -2.1f), V(-59.4f, 7.8f, -2.1f) };
        maze.AddRange(MazePath.Select(c => MazeCell(c.Item1, c.Item2)));
        var top = MazeCell(1, 5);
        maze.Add(V(top.x, 24f, top.z));
        maze.AddRange(new[] { V(-57.3f, 24.2f, 0f), V(-52f, 24.2f, 0f), V(-46f, 25.6f, -2f), V(-41.2f, 25.3f, 0f), V(-38f, 25.3f, 0f) });
        Sweep(maze, "vents to the bridge");
        Contained();
        Debug.Log("SUNKEN_FREIGHTER: robot-sized sweeps clear through the hold, crew quarters, engine room, " + MazePath.Length + " maze cells, vestibule and bridge.");
    }

    /// <summary>
    /// Robot-sized casts from inside the hold, engine room and crew quarters out toward both sides of the ship must all
    /// stop inside the ship's outline: none may slip through the plating and carry on into the sea beyond.
    /// </summary>
    static void Contained()
    {
        // Each probe: where it starts (stern space) and how far out to the side a wall must have stopped it.
        float Hull(Vector3 p) => HullHalfWidth(p.x, p.y) + 0.6f;
        float CrewSide(Vector3 p) => p.z > 1f ? 11.6f : 9.6f;
        var probes = new (string room, Vector3 at, Func<Vector3, float> limit)[]
        {
            ("cargo hold", V(-12f, 5f, 0f), Hull), ("cargo hold", V(-30f, 3f, 0f), Hull),
            ("engine room", V(-36f, 6f, 0f), Hull), ("engine room", V(-56f, 7f, 4f), Hull),
            ("crew quarters", V(-44f, 14.5f, 1f), CrewSide), ("crew quarters", V(-53f, 14.5f, 1f), CrewSide),
        };
        // Out to the sides: not up through the hold's open hatch, nor forward out of the break.
        int casts = 0;
        foreach (var (room, local, limit) in probes)
        {
            Vector3 from = stern.TransformPoint(local);
            foreach (float side in new[] { -1f, 1f })
                foreach (float angle in new[] { -12f, 0f, 12f })
                    foreach (float tilt in new[] { -15f, 0f, 5f })
                    {
                        Vector3 localDirection = Quaternion.Euler(-tilt * side, angle, 0f) * new Vector3(0f, 0f, side);
                        Vector3 direction = stern.TransformDirection(localDirection).normalized;
                        casts++;
                        string where = $"From the {room} at {local} (stern space), a robot-sized cast toward {(side > 0 ? "starboard" : "port")} ({angle} degrees round, {tilt} up)";
                        if (!Physics.SphereCast(from, 0.5f, direction, out var hit, 80f, ~0, QueryTriggerInteraction.Ignore))
                            throw new Exception(where + " passes out of the ship without touching anything.");
                        Vector3 stop = stern.InverseTransformPoint(hit.point);
                        if (Mathf.Abs(stop.z) > limit(stop))
                            throw new Exception(where + $" passes through the ship's side and stops on '{Path(hit.collider.transform)}' at {stop} (stern space).");
                    }
        }
        Debug.Log("SUNKEN_FREIGHTER: " + casts + " robot-sized casts from inside the hold, engine room and crew quarters all stop at the ship's sides.");
    }

    /// <summary>The stern hull's half-width at a station and height, in stern space (as the engine room bulkhead follows it).</summary>
    static float HullHalfWidth(float x, float y) =>
        (y <= 4f ? Mathf.Lerp(0.65f, 0.85f, (y - 1f) / 3f) : Mathf.Lerp(0.85f, 1f, (y - 4f) / 6.4f)) * DeckWidth(x);

    static void Sweep(List<Vector3> local, string label)
    {
        const float radius = 0.56f;
        for (int i = 1; i < local.Count; i++)
        {
            Vector3 a = stern.TransformPoint(local[i - 1]), b = stern.TransformPoint(local[i]);
            foreach (var c in Physics.OverlapSphere(a, radius, ~0, QueryTriggerInteraction.Ignore))
                if (Blocks(c)) throw new Exception($"The {label} route starts inside '{Path(c.transform)}' at {local[i - 1]} (stern space).");
            foreach (var hit in Physics.SphereCastAll(a, radius, (b - a).normalized, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore))
                if (Blocks(hit.collider)) throw new Exception($"The {label} route is blocked by '{Path(hit.collider.transform)}' between {local[i - 1]} and {local[i]} (stern space).");
        }
    }

    // The robot, the fish, walls BOOST breaks and doors that open don't count.
    static bool Blocks(Collider c) => c != null && c.GetComponentInParent<UnderwaterSwimController>() == null
        && c.GetComponentInParent<Breakpoint>() == null && c.GetComponentInParent<CaptainDoor>() == null && c.GetComponentInParent<RoamingFish>() == null;

    static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

    /// <summary>The middle of a maze cell, in stern space.</summary>
    public static Vector3 MazeCell(int i, int j) =>
        V(MazeX0 + (i + 0.5f) * (MazeX1 - MazeX0) / MazeCells, (MazeFloor + MazeTop) * 0.5f, MazeZ0 + (j + 0.5f) * (MazeZ1 - MazeZ0) / MazeCells);

    // ---------- Helpers ----------

    static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

    static float DeckWidth(float x)
    {
        for (int i = 1; i < HullXs.Length; i++) if (x <= HullXs[i]) return Mathf.Lerp(HullWs[i - 1], HullWs[i], Mathf.InverseLerp(HullXs[i - 1], HullXs[i], x));
        return HullWs[HullWs.Length - 1];
    }

    static void Hide(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t == null) throw new Exception("Expected '" + name + "' under " + parent.name);
        t.gameObject.SetActive(false);
    }

    static Transform Group(string name, Transform parent, Vector3 position, float yaw = 0f)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = position;
        t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return t;
    }

    static GameObject Cube(string name, Transform parent, Vector3 centre, Vector3 size, Material material, bool solid = true, bool still = true)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = centre;
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = material;
        if (!solid) UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
        g.isStatic = still;
        return g;
    }

    static GameObject Block(string name, Transform parent, Vector3 min, Vector3 max, Material material, bool solid = true) =>
        Cube(name, parent, (min + max) * 0.5f, max - min, material, solid);

    static void AddBox(GameObject go, Vector3 min, Vector3 max)
    {
        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = (min + max) * 0.5f;
        box.size = max - min;
    }

    static void Rod(string name, Transform parent, Vector3 a, Vector3 b, float radius, Material material, bool solid)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = (a + b) * 0.5f;
        g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, b - a);
        g.transform.localScale = V(radius * 2f, (b - a).magnitude * 0.5f, radius * 2f);
        g.GetComponent<Renderer>().sharedMaterial = material;
        if (!solid) UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
        g.isStatic = true;
    }

    static Light Lamp(string name, Transform parent, Vector3 position, Color colour, float intensity, float range)
    {
        var t = Group(name, parent, position);
        var light = t.gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = colour;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        return light;
    }

    /// <summary>
    /// A flat slab between a0 and a1 along an axis (0 x, 1 y, 2 z) covering u0-u1 and v0-v1 on the other two (for x: z
    /// and y; for y: x and z; for z: x and y), with rectangular holes (in u, v), made of as few boxes as it takes.
    /// </summary>
    static void Slab(string name, Transform parent, int axis, float a0, float a1, float u0, float u1, float v0, float v1, Material material, params Rect[] holes)
    {
        Vector3 P(float a, float u, float v) => axis == 0 ? V(a, v, u) : axis == 1 ? V(u, a, v) : V(u, v, a);
        var us = new List<float> { u0, u1 };
        var vs = new List<float> { v0, v1 };
        foreach (var h in holes)
        {
            us.Add(Mathf.Clamp(h.xMin, u0, u1)); us.Add(Mathf.Clamp(h.xMax, u0, u1));
            vs.Add(Mathf.Clamp(h.yMin, v0, v1)); vs.Add(Mathf.Clamp(h.yMax, v0, v1));
        }
        var uc = us.Distinct().OrderBy(x => x).ToArray();
        var vc = vs.Distinct().OrderBy(x => x).ToArray();
        bool Open(int i, int j) => holes.Any(h => h.Contains(new Vector2((uc[i] + uc[i + 1]) * 0.5f, (vc[j] + vc[j + 1]) * 0.5f)));
        int piece = 0;
        for (int j = 0; j < vc.Length - 1; j++)
        {
            int i = 0;
            while (i < uc.Length - 1)
            {
                if (Open(i, j)) { i++; continue; }
                int end = i;
                while (end + 1 < uc.Length - 1 && !Open(end + 1, j)) end++;
                Block(holes.Length == 0 ? name : name + " " + (++piece), parent, P(a0, uc[i], vc[j]), P(a1, uc[end + 1], vc[j + 1]), material);
                i = end + 1;
            }
        }
    }

    /// <summary>A solid slab with a convex outline (in z, y) between x0 and x1, for walls that follow the hull.</summary>
    static void Prism(string name, Transform parent, Vector2[] outline, float x0, float x1, Material material)
    {
        var mesh = new MeshBuilder();
        Vector3 centre = Vector3.zero;
        foreach (var p in outline) centre += V((x0 + x1) * 0.5f, p.y, p.x);
        centre /= outline.Length;
        Vector3 At(float x, Vector2 p) => V(x, p.y, p.x);
        for (int i = 1; i + 1 < outline.Length; i++)
        {
            mesh.Tri(At(x0, outline[0]), At(x0, outline[i]), At(x0, outline[i + 1]), Vector3.left);
            mesh.Tri(At(x1, outline[0]), At(x1, outline[i]), At(x1, outline[i + 1]), Vector3.right);
        }
        for (int i = 0; i < outline.Length; i++)
        {
            Vector2 a = outline[i], b = outline[(i + 1) % outline.Length];
            Vector3 mid = V((x0 + x1) * 0.5f, (a.y + b.y) * 0.5f, (a.x + b.x) * 0.5f);
            mesh.Quad(At(x0, a), At(x0, b), At(x1, b), At(x1, a), mid - centre);
        }
        mesh.Save(name, parent, material, true);
    }

    sealed class MeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<int> triangles = new List<int>();

        /// <summary>Adds a triangle, wound so it faces the given way.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a);
            if (normal.sqrMagnitude < 1e-8f) return;
            if (Vector3.Dot(normal, facing) < 0f) (b, c) = (c, b);
            int n = vertices.Count;
            vertices.AddRange(new[] { a, b, c });
            triangles.AddRange(new[] { n, n + 1, n + 2 });
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing)
        {
            Tri(a, b, c, facing);
            Tri(a, c, d, facing);
        }

        public void Save(string name, Transform parent, Material material, bool convex)
        {
            string path = Folder + "/Meshes/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { mesh = new Mesh(); AssetDatabase.CreateAsset(mesh, path); }
            else mesh.Clear();
            mesh.name = name;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = material;
            var collider = g.AddComponent<MeshCollider>();
            collider.convex = convex;
            collider.sharedMesh = mesh;
            g.isStatic = true;
        }
    }

    static void LoadMaterials()
    {
        Material Ship(string name) => AssetDatabase.LoadAssetAtPath<Material>(ShipMaterials + "/" + name + ".mat") ?? throw new Exception("Missing wreck material " + name);
        hull = Ship("Deep blue hull"); rust = Ship("Oxide red plating"); silt = Ship("Silted deck"); pale = Ship("Weathered ivory");
        glass = Ship("Dead bridge windows"); steel = Ship("Exposed frames"); green = Ship("Algae freight");
        beaconGlow = Mat("Beacon glow", new Color(0.12f, 0.1f, 0.06f), new Color(1f, 0.72f, 0.2f) * 2f);
        faceGlow = Mat("Light box face", new Color(0.16f, 0.14f, 0.11f), new Color(0.02f, 0.016f, 0.01f), 0.5f);
        paint = Mat("Crew stripe paint", new Color(0.92f, 0.8f, 0.38f), null, 0.35f);
        tabletGlow = Mat("Data tablet glow", new Color(0.2f, 0.15f, 0.06f), new Color(1f, 0.72f, 0.3f) * 2.5f);
        crackedGlass = Mat("Cracked bridge glass", new Color(0.1f, 0.18f, 0.2f), null, 0.75f);
        crackLines = Mat("Crack lines", new Color(0.65f, 0.75f, 0.75f), new Color(0.08f, 0.1f, 0.1f));
        emergencyLens = Mat("Emergency lamp lens", new Color(0.3f, 0.04f, 0.03f), new Color(1f, 0.15f, 0.1f) * 2f);
        relicGlow = Mat("Quest piece glow", new Color(0.3f, 0.6f, 0.65f), new Color(0.4f, 0.95f, 1f) * 3f, 0.8f);
        screenGlow = Mat("Access screen", new Color(0.08f, 0.02f, 0.02f), new Color(1f, 0.3f, 0.36f) * 1.1f, 0.6f);
        cabin = Mat("Cabin fittings", new Color(0.3f, 0.29f, 0.25f), null, 0.1f);
    }

    static Material Mat(string name, Color colour, Color? emission = null, float smoothness = 0.15f)
    {
        string path = Folder + "/Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", colour);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Cull", 0f);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else m.DisableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Sets serialized fields by name (private ones included), failing loudly on a name that isn't there.</summary>
    static void Set(UnityEngine.Object target, params (string name, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (name, value) in values)
        {
            var p = so.FindProperty(name) ?? throw new Exception(target.GetType().Name + " has no serialized field '" + name + "'");
            switch (value)
            {
                case null: p.objectReferenceValue = null; break;
                case float f: p.floatValue = f; break;
                case bool b: p.boolValue = b; break;
                case int i: p.intValue = i; break;
                case string s: p.stringValue = s; break;
                case string[] texts:
                    p.arraySize = texts.Length;
                    for (int k = 0; k < texts.Length; k++) p.GetArrayElementAtIndex(k).stringValue = texts[k];
                    break;
                case Color c: p.colorValue = c; break;
                case Vector3 v: p.vector3Value = v; break;
                case Enum e: p.intValue = Convert.ToInt32(e); break;
                case UnityEngine.Object[] list:
                    p.arraySize = list.Length;
                    for (int k = 0; k < list.Length; k++) p.GetArrayElementAtIndex(k).objectReferenceValue = list[k];
                    break;
                case UnityEngine.Object o: p.objectReferenceValue = o; break;
                default: throw new Exception("Can't set " + name + " to a " + value.GetType().Name);
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
