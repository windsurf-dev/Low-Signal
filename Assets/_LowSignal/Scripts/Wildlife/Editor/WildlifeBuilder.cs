using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Puts the harmless wildlife into every level, under a "Wildlife (harmless)" group (replaced on each run):
///  - The Shallows: schools of sardines and plastic bags drifting like jellyfish.
///  - DeepReach: schools of silversides, giant crabs on the open seabed round the wreck, and a plastic-crusted whale
///    circling high over it.
///  - The underwater city: schools of lanternfish, lit by their own glowing spots.
/// Places are found near the way through each level (checkpoints, recharge stations, caches, pickups, exits and where
/// the robot starts), in sight of it, from a fixed seed so a rebuild puts them back in the same places. Every school's
/// and jelly's whole home sphere is open water (clear of everything, under the Shallows' surface), each crab has level
/// footing all round and open water above, and the whale's loop is clear for a whale-sized sphere all the way round.
/// Builds the models first (WildlifeModels). Exits batch runs with 0 after WILDLIFE_PASS, or 1.
/// </summary>
public static class WildlifeBuilder
{
    public const string GroupName = "Wildlife (harmless)";
    public const string ShallowsScene = "Assets/_LowSignal/Scenes/Shallows.unity";
    public const string DeepReachScene = "Assets/_LowSignal/Scenes/DeepReach.unity";
    public const string CityScene = "Assets/_LowSignal/Scenes/UnderwaterCity.unity";
    const string WreckName = "05 - Cargo wreck - MERIDIAN";
    /// <summary>Clearance round the whale's path: its body, flippers and flukes.</summary>
    public const float WhaleClearance = 32.5f;

    [MenuItem("Low Signal/Wildlife/Build and place wildlife in every level")]
    public static void BuildMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string open = SceneManager.GetActiveScene().path;
        Build();
        if (!string.IsNullOrEmpty(open)) EditorSceneManager.OpenScene(open);
    }

    public static void BuildBatch()
    {
        try
        {
            Build();
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Debug.Log("WILDLIFE_FAIL: " + e.Message);
            EditorApplication.Exit(1);
        }
    }

    public static void Build()
    {
        WildlifeModels.Build();
        var sardine = Load(WildlifeModels.SardinePrefab);
        var silverside = Load(WildlifeModels.SilversidePrefab);
        var lanternfish = Load(WildlifeModels.LanternfishPrefab);
        var jelly = Load(WildlifeModels.JellyPrefab);
        var blueJelly = Load(WildlifeModels.BlueJellyPrefab);
        var crab = Load(WildlifeModels.CrabPrefab);
        var whale = Load(WildlifeModels.WhalePrefab);

        var report = new List<string>();
        Populate(ShallowsScene, 101, (group, spots) =>
        {
            report.Add("Shallows: " + Schools(group, spots, sardine, "sardines", 7, 26, 5f, 1.5f, 5.5f));
            int jellies = 0;
            for (int i = 0; i < 12; i++)
            {
                var at = spots.Open(2.6f, 5f, 26f, 2f, 11f, 1.5f);
                if (at == null) continue;
                var made = Place(i % 3 == 2 ? blueJelly : jelly, group, "Plastic bag jelly " + (i + 1), at.Value, Quaternion.Euler(0f, i * 47f, 0f));
                Set(made.GetComponent<PlasticBagJelly>(), ("homeRadius", 2.6f));
                jellies++;
            }
            Require(jellies >= 9, "Only " + jellies + " of 12 plastic bag jellies found open water in the Shallows.");
            report.Add(jellies + " plastic bag jellies");
        });
        Populate(DeepReachScene, 202, (group, spots) =>
        {
            report.Add("DeepReach: " + Schools(group, spots, silverside, "silversides", 6, 22, 5f, 1.2f, 4.5f));
            int crabs = 0;
            for (int i = 0; i < 5; i++)
            {
                var floor = spots.Floor(6f, 5f, 45f, 3f);
                if (floor == null) continue;
                var made = Place(crab, group, "Giant crab " + (i + 1), floor.Value, Quaternion.Euler(0f, i * 71f, 0f));
                Set(made.GetComponent<GiantCrab>(), ("homeRadius", 6f));
                crabs++;
            }
            Require(crabs >= 4, "Only " + crabs + " of 5 giant crabs found open, level seabed in DeepReach.");
            report.Add(crabs + " giant crabs");
            report.Add(Whale(group, whale));
        });
        Populate(CityScene, 303, (group, spots) =>
        {
            report.Add("UnderwaterCity: " + Schools(group, spots, lanternfish, "lanternfish", 6, 18, 4.5f, 1.0f, 4f));
        });
        Debug.Log("WILDLIFE_PASS: " + string.Join("; ", report));
    }

    static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path) ?? throw new Exception("Missing " + path);

    static void Populate(string path, int seed, Action<Transform, Spots> fill)
    {
        var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        foreach (var old in scene.GetRootGameObjects().Where(g => g.name == GroupName)) UnityEngine.Object.DestroyImmediate(old);
        Physics.SyncTransforms();
        var group = new GameObject(GroupName).transform;
        fill(group, new Spots(seed, Anchors()));
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    /// <summary>Where the way through the level goes: the robot's start and everything it's sent to.</summary>
    static List<Vector3> Anchors()
    {
        var anchors = new List<Vector3>();
        void All<T>() where T : Component
        {
            foreach (var found in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) anchors.Add(found.transform.position);
        }
        All<UnderwaterSwimController>();
        All<Checkpoint>();
        All<RechargeStation>();
        All<BlueprintCache>();
        All<PickupItem>();
        All<QuestPiece>();
        All<LevelExit>();
        Require(anchors.Count > 0, "Nothing in " + SceneManager.GetActiveScene().name + " to put wildlife near.");
        // The same order every run, so the same seed finds the same places.
        return anchors.OrderBy(a => a.x).ThenBy(a => a.z).ThenBy(a => a.y).ToList();
    }

    static string Schools(Transform group, Spots spots, GameObject fish, string kind, int want, int count, float radius, float speed, float flee)
    {
        int made = 0;
        for (int i = 0; i < want; i++)
        {
            var at = spots.Open(radius, 6f, 28f, 1.5f, 9f, 2f);
            if (at == null) continue;
            var school = new GameObject("School of " + kind + " " + (i + 1)).AddComponent<FishSchool>();
            school.transform.SetParent(group, false);
            school.transform.position = at.Value;
            Set(school, ("fishPrefab", fish), ("count", count), ("homeRadius", radius), ("cruiseSpeed", speed), ("fleeSpeed", speed * 3.4f),
                ("fleeRadius", flee), ("seed", 1000 + i));
            made++;
        }
        Require(made >= want - 1, "Only " + made + " of " + want + " schools of " + kind + " found open water in " + SceneManager.GetActiveScene().name + ".");
        return made + " schools of " + kind;
    }

    static GameObject Place(GameObject prefab, Transform group, string name, Vector3 at, Quaternion rotation)
    {
        var made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
        made.name = name;
        made.transform.SetPositionAndRotation(at, rotation);
        // Kept as overrides on the prefab instance, or the scene would save the prefab's own values.
        PrefabUtility.RecordPrefabInstancePropertyModifications(made);
        PrefabUtility.RecordPrefabInstancePropertyModifications(made.transform);
        return made;
    }

    /// <summary>The whale's loop: round the wreck, high over it, as low and close as a clear loop allows.</summary>
    static string Whale(Transform group, GameObject prefab)
    {
        var wreck = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == WreckName);
        Require(wreck != null, "DeepReach has no '" + WreckName + "' for the whale to circle.");
        var renderers = wreck.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);

        var made = Place(prefab, group, "Plastic whale", bounds.center, Quaternion.identity);
        var whale = made.GetComponent<PlasticWhale>();
        foreach (float height in new[] { 12f, 18f, 24f, 30f, 8f, 38f })
            foreach (float radius in new[] { 42f, 50f, 36f, 58f, 30f })
            {
                var centre = new Vector3(bounds.center.x, bounds.max.y + height, bounds.center.z);
                whale.SetPath(centre, radius, 4f, true);
                if (!LoopClear(whale)) continue;
                PrefabUtility.RecordPrefabInstancePropertyModifications(whale);
                PrefabUtility.RecordPrefabInstancePropertyModifications(whale.transform);
                return $"a plastic whale circling {radius} m round the wreck, {height} m over its top";
            }
        throw new Exception("No loop round the wreck is clear for the whale.");
    }

    /// <summary>A whale-sized sphere swept all the way round the whale's loop touches nothing.</summary>
    public static bool LoopClear(PlasticWhale whale)
    {
        const int steps = 180;
        for (int i = 0; i < steps; i++)
        {
            Vector3 a = whale.PathPoint(i * Mathf.PI * 2f / steps), b = whale.PathPoint((i + 1) * Mathf.PI * 2f / steps);
            if (Physics.CheckSphere(a, WhaleClearance, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.SphereCast(a, WhaleClearance, (b - a).normalized, out _, (b - a).magnitude, ~0, QueryTriggerInteraction.Ignore)) return false;
        }
        return true;
    }

    /// <summary>Finds places near the anchors from a fixed seed, keeping them apart.</summary>
    sealed class Spots
    {
        readonly System.Random random;
        readonly List<Vector3> anchors;
        readonly List<(Vector3 at, float radius)> taken = new List<(Vector3, float)>();

        public Spots(int seed, List<Vector3> anchors)
        {
            random = new System.Random(seed);
            this.anchors = anchors;
        }

        float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);

        Vector3 Around(Vector3 anchor, float near, float far)
        {
            float heading = Next(0f, Mathf.PI * 2f), distance = Next(near, far);
            return anchor + new Vector3(Mathf.Cos(heading), 0f, Mathf.Sin(heading)) * distance;
        }

        bool Apart(Vector3 at, float radius, float spacing) => taken.All(t => (t.at - at).magnitude >= t.radius + radius + spacing);

        static bool Sees(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, ~0, QueryTriggerInteraction.Ignore);

        /// <summary>A sphere of open water near the way through, over the ground, in sight of it.</summary>
        public Vector3? Open(float radius, float near, float far, float lowest, float highest, float spacing)
        {
            for (int tries = 0; tries < 600; tries++)
            {
                Vector3 anchor = anchors[random.Next(anchors.Count)];
                Vector3 at = Around(anchor, near, far) + Vector3.up * Next(lowest, highest) + Vector3.up * radius;
                if (Physics.CheckSphere(at, radius + 1f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(at, Vector3.down, out RaycastHit ground, 40f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (ground.distance > radius + 14f) continue;
                if (!Sees(anchor + Vector3.up * 1.2f, at)) continue;
                if (!Apart(at, radius, spacing)) continue;
                taken.Add((at, radius));
                return at;
            }
            return null;
        }

        /// <summary>Open, level seabed with open water over it and footing all round, near the way through and in sight of it.</summary>
        public Vector3? Floor(float wander, float near, float far, float spacing)
        {
            for (int tries = 0; tries < 2000; tries++)
            {
                Vector3 anchor = anchors[random.Next(anchors.Count)];
                Vector3 above = Around(anchor, near, far) + Vector3.up * 12f;
                if (!Physics.Raycast(above, Vector3.down, out RaycastHit ground, 45f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (ground.collider.attachedRigidbody != null || ground.normal.y < 0.85f) continue;
                Vector3 at = ground.point;
                if (Physics.Raycast(at + Vector3.up * 0.5f, Vector3.up, 25f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.CheckSphere(at + Vector3.up * 1.4f, 1.1f, ~0, QueryTriggerInteraction.Ignore)) continue;
                bool footing = true;
                for (int k = 0; k < 8 && footing; k++)
                {
                    float a = k * Mathf.PI / 4f;
                    Vector3 probe = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * wander * 0.8f + Vector3.up * 6f;
                    footing = Physics.Raycast(probe, Vector3.down, out RaycastHit under, 12f, ~0, QueryTriggerInteraction.Ignore)
                        && under.collider.attachedRigidbody == null && under.normal.y > 0.7f && Mathf.Abs(under.point.y - at.y) < 3f;
                }
                if (!footing) continue;
                if (!Sees(anchor + Vector3.up * 1.2f, at + Vector3.up * 1.2f)) continue;
                if (!Apart(at, wander, spacing)) continue;
                taken.Add((at, wander));
                return at;
            }
            return null;
        }
    }

    static void Set(UnityEngine.Object target, params (string name, object value)[] values)
    {
        var so = new SerializedObject(target);
        foreach (var (name, value) in values)
        {
            var p = so.FindProperty(name) ?? throw new Exception(target.GetType().Name + " has no serialized field '" + name + "'");
            switch (value)
            {
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
                case bool b: p.boolValue = b; break;
                case UnityEngine.Object o: p.objectReferenceValue = o; break;
                default: throw new Exception("Can't set " + name + " to a " + value.GetType().Name);
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
