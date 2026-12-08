using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Makes the harmless wildlife's models from code and saves them, with their materials and prefabs, under
/// Characters/Wildlife:
///  - Sardine (the Shallows), Silverside (DeepReach) and Lanternfish (the city, with glowing spots): a slim body and a
///    forked tail that beats, for FishSchool.
///  - Plastic bag jelly, clear and blue: a crumpled bag that pulses, with its handles and torn strips trailing.
///  - Giant crab: a ridged shell on eight jointed legs, with two claws whose pincers open.
///  - Plastic whale: a great whale crusted with bottle caps and plastic barnacles in bright colours, its tail, flukes
///    and long flippers separate so they can move.
/// Run again after changing a shape: meshes, materials and prefabs are updated in place, so scenes keep them.
/// </summary>
public static class WildlifeModels
{
    public const string Root = "Assets/_LowSignal/Characters/Wildlife";
    public const string SardinePrefab = Root + "/Sardine.prefab";
    public const string SilversidePrefab = Root + "/Silverside.prefab";
    public const string LanternfishPrefab = Root + "/Lanternfish.prefab";
    public const string JellyPrefab = Root + "/Plastic bag jelly.prefab";
    public const string BlueJellyPrefab = Root + "/Plastic bag jelly (blue).prefab";
    public const string CrabPrefab = Root + "/Giant crab.prefab";
    public const string WhalePrefab = Root + "/Plastic whale.prefab";

    [MenuItem("Low Signal/Wildlife/Build wildlife models")]
    public static void Build()
    {
        Directory.CreateDirectory(Root + "/Meshes");
        Directory.CreateDirectory(Root + "/Materials");
        AssetDatabase.Refresh();
        Fish();
        Jellies();
        Crab();
        Whale();
        AssetDatabase.SaveAssets();
        Debug.Log("WILDLIFE_MODELS: sardine, silverside, lanternfish, plastic bag jellies, giant crab and plastic whale saved under " + Root);
    }

    // ---------- Fish ----------

    static void Fish()
    {
        // Stations along the body, nose (+Z) to tail: half-width and half-height at each.
        float[] z = { 0.15f, 0.14f, 0.12f, 0.09f, 0.05f, 0f, -0.05f, -0.09f, -0.12f, -0.135f };
        float[] slimW = { 0f, 0.008f, 0.015f, 0.02f, 0.023f, 0.022f, 0.017f, 0.01f, 0.005f, 0.004f };
        float[] slimH = { 0f, 0.01f, 0.022f, 0.032f, 0.038f, 0.037f, 0.029f, 0.018f, 0.01f, 0.008f };
        float[] bluntW = { 0f, 0.012f, 0.019f, 0.022f, 0.023f, 0.021f, 0.016f, 0.01f, 0.005f, 0.004f };
        float[] bluntH = { 0f, 0.016f, 0.028f, 0.035f, 0.037f, 0.034f, 0.027f, 0.017f, 0.01f, 0.008f };
        Mesh slim = FishBody("Sardine body", z, slimW, slimH, 0.006f, false);
        Mesh blunt = FishBody("Lanternfish body", z, bluntW, bluntH, 0.0105f, true);
        Mesh tail = FishTail("Fish tail");

        var eye = Lit("Fish eye", new Color(0.02f, 0.02f, 0.03f), 0.3f, 0.95f);
        var sardine = new[]
        {
            Lit("Sardine back", new Color(0.1f, 0.3f, 0.42f), 0.55f, 0.82f), Lit("Sardine belly", new Color(0.8f, 0.86f, 0.9f), 0.7f, 0.86f),
            Lit("Sardine fin", new Color(0.55f, 0.64f, 0.68f), 0.2f, 0.6f), eye,
        };
        var silverside = new[]
        {
            Lit("Silverside back", new Color(0.07f, 0.12f, 0.16f), 0.6f, 0.82f), Lit("Silverside belly", new Color(0.58f, 0.62f, 0.66f), 0.8f, 0.88f),
            Lit("Silverside fin", new Color(0.32f, 0.38f, 0.42f), 0.2f, 0.6f), eye,
        };
        var lanternfish = new[]
        {
            Lit("Lanternfish back", new Color(0.05f, 0.06f, 0.08f), 0.4f, 0.75f), Lit("Lanternfish belly", new Color(0.16f, 0.18f, 0.22f), 0.6f, 0.8f),
            Lit("Lanternfish fin", new Color(0.1f, 0.12f, 0.15f), 0.2f, 0.5f), Lit("Lanternfish eye", new Color(0.05f, 0.08f, 0.1f), 0.5f, 0.95f),
            Lit("Lanternfish photophore", new Color(0.3f, 0.75f, 1f), 0f, 0.5f, new Color(0.45f, 1.3f, 2.2f)),
        };
        FishPrefab(SardinePrefab, slim, tail, sardine);
        FishPrefab(SilversidePrefab, slim, tail, silverside);
        FishPrefab(LanternfishPrefab, blunt, tail, lanternfish);
    }

    static float Station(float[] at, float[] value, float z)
    {
        for (int i = 1; i < at.Length; i++)
            if (z >= at[i]) return Mathf.Lerp(value[i - 1], value[i], Mathf.InverseLerp(at[i - 1], at[i], z));
        return value[value.Length - 1];
    }

    /// <summary>Parts: 0 back, 1 belly, 2 fins, 3 eyes, 4 glowing spots (lanternfish).</summary>
    static Mesh FishBody(string name, float[] z, float[] w, float[] h, float eye, bool glow)
    {
        var kit = new Kit(glow ? 5 : 4);
        const int segments = 10;
        var rings = new List<Vector3[]>();
        for (int i = 0; i < z.Length; i++)
        {
            var ring = new Vector3[segments];
            for (int j = 0; j < segments; j++)
            {
                float a = j * Mathf.PI * 2f / segments;
                ring[j] = new Vector3(Mathf.Cos(a) * w[i], Mathf.Sin(a) * h[i], z[i]);
            }
            rings.Add(ring);
        }
        kit.Loft(rings, false, true, centre => centre.y > 0.004f ? 0 : 1);

        // Fins, in the fish's middle plane (outlines in z, y).
        kit.Use(2);
        kit.Slab(new[] { V2(0.035f, 0.03f), V2(0.0f, 0.06f), V2(-0.03f, 0.026f) }, Vector3.zero, Vector3.forward, Vector3.up, 0.003f);
        kit.Slab(new[] { V2(-0.04f, -0.024f), V2(-0.075f, -0.042f), V2(-0.09f, -0.014f) }, Vector3.zero, Vector3.forward, Vector3.up, 0.003f);
        // Little pectoral fins behind the gills, angled back and down.
        foreach (float side in new[] { -1f, 1f })
        {
            float gill = 0.075f;
            Vector3 root = new Vector3(side * Station(z, w, gill) * 0.9f, -Station(z, h, gill) * 0.35f, gill);
            Vector3 back = new Vector3(side * 0.35f, -0.3f, -1f).normalized;
            Vector3 down = Vector3.Cross(back, Vector3.right * side).normalized;
            kit.Slab(new[] { V2(0f, 0f), V2(0.03f, 0.006f), V2(0.026f, -0.006f) }, root, back, down, 0.002f);
        }

        kit.Use(3);
        float eyeZ = 0.112f, eyeY = Station(z, h, eyeZ) * 0.3f;
        float eyeX = Station(z, w, eyeZ) * Mathf.Sqrt(1f - 0.09f) * 0.92f;
        foreach (float side in new[] { -1f, 1f }) kit.Ellipsoid(new Vector3(side * eyeX, eyeY, eyeZ), Vector3.one * eye, 5, 8);

        if (glow)
        {
            // Rows of glowing spots along the belly, and one by each eye.
            kit.Use(4);
            for (int k = 0; k < 8; k++)
            {
                float at = 0.085f - k * 0.022f;
                float sx = Station(z, w, at), sy = Station(z, h, at);
                foreach (float side in new[] { -1f, 1f })
                    kit.Ellipsoid(new Vector3(side * sx * 0.72f, -sy * 0.68f, at), Vector3.one * 0.0042f, 3, 6);
            }
            foreach (float side in new[] { -1f, 1f })
                kit.Ellipsoid(new Vector3(side * eyeX * 0.9f, eyeY - eye * 1.6f, eyeZ + 0.006f), Vector3.one * 0.0045f, 3, 6);
        }
        return kit.Save(Root + "/Meshes/" + name + ".asset");
    }

    /// <summary>A forked tail fin, from its root at the origin back along -Z.</summary>
    static Mesh FishTail(string name)
    {
        var kit = new Kit(1);
        kit.Slab(new[] { V2(0.01f, 0.008f), V2(-0.055f, 0.05f), V2(-0.063f, 0.04f), V2(-0.038f, 0f), V2(-0.063f, -0.04f), V2(-0.055f, -0.05f), V2(0.01f, -0.008f) },
            Vector3.zero, Vector3.forward, Vector3.up, 0.003f);
        return kit.Save(Root + "/Meshes/" + name + ".asset");
    }

    static void FishPrefab(string path, Mesh body, Mesh tail, Material[] materials)
    {
        var root = new GameObject(Path.GetFileNameWithoutExtension(path));
        Part(root.transform, "Body", body, materials, Vector3.zero, Quaternion.identity, false);
        Part(root.transform, "Tail", tail, new[] { materials[2] }, new Vector3(0f, 0f, -0.125f), Quaternion.identity, false);
        SavePrefab(root, path);
    }

    // ---------- Plastic bag jellies ----------

    static void Jellies()
    {
        var clear = Lit("Plastic bag", new Color(0.93f, 0.95f, 0.97f, 0.34f), 0f, 0.85f, null, true);
        var blue = Lit("Plastic bag (blue)", new Color(0.6f, 0.76f, 0.95f, 0.42f), 0f, 0.85f, null, true);
        var random = new System.Random(7);

        // The bag, upside down: its bottom is the bell, its mouth the open end hanging down. Crumpled, a little flat.
        float[] ys = { 0f, -0.04f, -0.12f, -0.25f, -0.42f, -0.58f, -0.7f };
        float[] rs = { 0f, 0.16f, 0.27f, 0.33f, 0.34f, 0.31f, 0.27f };
        const int segments = 16;
        var rings = new List<Vector3[]>();
        for (int i = 0; i < ys.Length; i++)
        {
            var ring = new Vector3[segments];
            for (int j = 0; j < segments; j++)
            {
                float a = j * Mathf.PI * 2f / segments;
                float crumple = i == 0 ? 1f : 1f + Next(random, -0.13f, 0.13f);
                float y = ys[i] + (i == 0 ? 0f : Next(random, -0.015f, 0.015f)) + (i == ys.Length - 1 ? Next(random, -0.05f, 0.04f) : 0f);
                ring[j] = new Vector3(Mathf.Cos(a) * rs[i] * crumple, y, Mathf.Sin(a) * rs[i] * crumple * 0.72f);
            }
            rings.Add(ring);
        }
        var bag = new Kit(1);
        bag.Loft(rings, false, false);
        Mesh bagMesh = bag.Save(Root + "/Meshes/Plastic bag.asset", true);

        // The handles: loops hanging from the mouth, front and back. Built round their own top, where they hang from.
        var loop = new Kit(1);
        var line = new List<Vector3>();
        var across = new List<Vector3>();
        for (int i = 0; i <= 12; i++)
        {
            float a = Mathf.PI * i / 12f;
            line.Add(new Vector3(Mathf.Cos(a) * 0.11f, -Mathf.Sin(a) * 0.3f, 0f));
            across.Add(Vector3.forward);
        }
        loop.Ribbon(line, across, i => 0.045f);
        Mesh handle = loop.Save(Root + "/Meshes/Plastic bag handle.asset", true);

        // Torn strips: twisting, tapering ribbons.
        var strips = new Mesh[3];
        for (int s = 0; s < strips.Length; s++)
        {
            var kit = new Kit(1);
            float length = 0.38f + s * 0.1f, wave = Next(random, 0.03f, 0.06f), twist = Next(random, 60f, 130f);
            line.Clear();
            across.Clear();
            for (int i = 0; i <= 10; i++)
            {
                float t = i / 10f;
                line.Add(new Vector3(Mathf.Sin(t * Mathf.PI * 1.5f) * wave, -t * length, Mathf.Sin(t * Mathf.PI) * wave * 0.5f));
                across.Add(Quaternion.Euler(0f, t * twist, 0f) * Vector3.right);
            }
            kit.Ribbon(line, across, i => Mathf.Lerp(0.06f, 0.015f, i / 10f));
            strips[s] = kit.Save(Root + "/Meshes/Plastic bag strip " + (s + 1) + ".asset", true);
        }

        foreach (var (path, material) in new[] { (JellyPrefab, clear), (BlueJellyPrefab, blue) })
        {
            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            root.AddComponent<PlasticBagJelly>();
            var mats = new[] { material };
            Part(root.transform, "Bag", bagMesh, mats, Vector3.zero, Quaternion.identity, false);
            Part(root.transform, "Strip handle front", handle, mats, new Vector3(0f, -0.68f, 0.17f), Quaternion.identity, false);
            Part(root.transform, "Strip handle back", handle, mats, new Vector3(0f, -0.68f, -0.17f), Quaternion.identity, false);
            float[] around = { 40f, 165f, 265f };
            for (int s = 0; s < strips.Length; s++)
            {
                float a = around[s] * Mathf.Deg2Rad;
                Part(root.transform, "Strip " + (s + 1), strips[s], mats, new Vector3(Mathf.Cos(a) * 0.25f, -0.69f, Mathf.Sin(a) * 0.18f), Quaternion.Euler(0f, -around[s], 0f), false);
            }
            SavePrefab(root, path);
        }
    }

    // ---------- Giant crab ----------

    public const float CrabBodyHeight = 0.7f;

    static void Crab()
    {
        var shell = Lit("Crab shell", new Color(0.5f, 0.17f, 0.09f), 0.05f, 0.5f);
        var under = Lit("Crab underside", new Color(0.78f, 0.62f, 0.48f), 0f, 0.35f);
        var dark = Lit("Crab claw tips", new Color(0.09f, 0.07f, 0.06f), 0.1f, 0.6f);
        var eye = Lit("Crab eye", new Color(0.02f, 0.02f, 0.02f), 0.2f, 0.95f);
        var random = new System.Random(11);

        // The shell: broad and low, flat beneath, with a toothed front edge and knobbly top. Parts: shell, underside, eyes.
        var body = new Kit(3);
        body.Ellipsoid(Vector3.zero, new Vector3(0.78f, 0.34f, 0.58f), 10, 24, p =>
        {
            if (p.y < 0f) p.y *= 0.55f;
            float angle = Mathf.Atan2(p.z, p.x);
            if (p.z > 0.1f && p.y > -0.05f)
            {
                float teeth = 1f + 0.05f * Mathf.Abs(Mathf.Sin(angle * 9f));
                p.x *= teeth;
                p.z *= teeth;
            }
            if (p.y > 0.12f) p.y += 0.025f * Mathf.Sin(p.x * 17f) * Mathf.Sin(p.z * 13f);
            return p;
        }, centre => centre.y < -0.06f ? 1 : 0);
        body.Use(0);
        foreach (float side in new[] { -1f, 1f }) body.Tube(new Vector3(side * 0.17f, 0.14f, 0.44f), new Vector3(side * 0.21f, 0.34f, 0.52f), 0.035f, 0.028f, 6, false, false);
        body.Use(2);
        foreach (float side in new[] { -1f, 1f }) body.Ellipsoid(new Vector3(side * 0.215f, 0.37f, 0.53f), Vector3.one * 0.055f, 5, 8);
        Mesh bodyMesh = body.Save(Root + "/Meshes/Crab body.asset");

        // Leg segments run along +X from their joint. Parts: shell, dark tip.
        var upper = new Kit(2);
        upper.Tube(Vector3.zero, new Vector3(0.95f, 0f, 0f), 0.085f, 0.065f, 8, true, false);
        upper.Ellipsoid(new Vector3(0.95f, 0f, 0f), Vector3.one * 0.075f, 5, 8);
        Mesh upperMesh = upper.Save(Root + "/Meshes/Crab leg upper.asset");
        var lower = new Kit(2);
        lower.Tube(Vector3.zero, new Vector3(0.82f, 0f, 0f), 0.066f, 0.042f, 8, true, false);
        lower.Use(1);
        lower.Tube(new Vector3(0.82f, 0f, 0f), new Vector3(LowerLeg, 0f, 0f), 0.042f, 0.006f, 8, false, true);
        Mesh lowerMesh = lower.Save(Root + "/Meshes/Crab leg lower.asset");

        var arm = new Kit(2);
        arm.Tube(Vector3.zero, new Vector3(0.6f, 0f, 0f), 0.1f, 0.085f, 8, true, false);
        arm.Ellipsoid(new Vector3(0.6f, 0f, 0f), Vector3.one * 0.095f, 5, 8);
        Mesh armMesh = arm.Save(Root + "/Meshes/Crab arm.asset");
        var claw = new Kit(2);
        claw.Ellipsoid(new Vector3(0.26f, 0f, 0f), new Vector3(0.3f, 0.16f, 0.13f), 6, 10);
        claw.Tube(new Vector3(0.48f, -0.05f, 0f), new Vector3(0.66f, -0.065f, 0f), 0.07f, 0.045f, 8, false, false);
        claw.Use(1);
        claw.Tube(new Vector3(0.66f, -0.065f, 0f), new Vector3(0.86f, -0.04f, 0f), 0.045f, 0.008f, 8, false, true);
        Mesh clawMesh = claw.Save(Root + "/Meshes/Crab claw.asset");
        var pincer = new Kit(2);
        pincer.Tube(Vector3.zero, new Vector3(0.2f, 0.01f, 0f), 0.058f, 0.04f, 8, true, false);
        pincer.Use(1);
        pincer.Tube(new Vector3(0.2f, 0.01f, 0f), new Vector3(0.38f, -0.03f, 0f), 0.04f, 0.007f, 8, false, true);
        Mesh pincerMesh = pincer.Save(Root + "/Meshes/Crab pincer.asset");

        var root = new GameObject("Giant crab");
        root.AddComponent<GiantCrab>();
        var limbMaterials = new[] { shell, dark };
        var bodyPart = Part(root.transform, "Body", bodyMesh, new[] { shell, under, eye }, new Vector3(0f, CrabBodyHeight, 0f), Quaternion.identity, true);
        // Four legs a side, fanned from forward to back; each rises from the shell, then bends down to the ground.
        float[] legZ = { 0.22f, 0.03f, -0.16f, -0.33f };
        float[] legYaw = { -25f, -8f, 10f, 28f };
        for (int i = 0; i < 4; i++)
        {
            float x = 0.78f * Mathf.Sqrt(1f - (legZ[i] / 0.58f) * (legZ[i] / 0.58f)) * 0.92f;
            foreach (float side in new[] { 1f, -1f })
            {
                float yaw = side > 0f ? legYaw[i] : 180f - legYaw[i];
                var hip = Part(bodyPart, "Leg " + (side > 0f ? "R" : "L") + (i + 1), upperMesh, limbMaterials, new Vector3(side * x, -0.06f, legZ[i]),
                    Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, HipRise), true);
                Part(hip, "Knee", lowerMesh, limbMaterials, new Vector3(0.95f, 0f, 0f), Quaternion.Euler(0f, 0f, -100f), true);
            }
        }
        foreach (float side in new[] { 1f, -1f })
        {
            var shoulder = Part(bodyPart, "Arm " + (side > 0f ? "R" : "L"), armMesh, limbMaterials, new Vector3(side * 0.42f, 0f, 0.47f),
                Quaternion.Euler(0f, side > 0f ? -55f : 235f, 0f) * Quaternion.Euler(0f, 0f, 10f), true);
            var hand = Part(shoulder, "Claw", clawMesh, limbMaterials, new Vector3(0.6f, 0f, 0f), Quaternion.Euler(0f, side > 0f ? -50f : 50f, 0f) * Quaternion.Euler(0f, 0f, -5f), true);
            Part(hand, "Pincer", pincerMesh, limbMaterials, new Vector3(0.46f, 0.07f, 0f), Quaternion.Euler(0f, 0f, -8f), true);
        }
        SavePrefab(root, CrabPrefab);
    }

    const float HipRise = 25f;
    // Long enough that, at rest, the tip of each leg just reaches the ground under the crab.
    static readonly float LowerLeg = (CrabBodyHeight - 0.06f + 0.95f * Mathf.Sin(HipRise * Mathf.Deg2Rad)) / Mathf.Sin(75f * Mathf.Deg2Rad);

    // ---------- Plastic whale ----------

    // The body, nose (+Z) back to where the tail joins: half-width and half-height.
    static readonly float[] WhaleZ = { 8.2f, 8.1f, 7.7f, 7f, 6f, 4.5f, 2.5f, 0.5f, -1.5f, -3f };
    static readonly float[] WhaleW = { 0f, 0.45f, 0.95f, 1.35f, 1.65f, 1.85f, 1.9f, 1.75f, 1.4f, 1.05f };
    static readonly float[] WhaleH = { 0f, 0.35f, 0.75f, 1.05f, 1.35f, 1.6f, 1.65f, 1.55f, 1.3f, 1.05f };

    /// <summary>A point on the whale's body at a station and an angle round it (0 is its right side, 90 its back).</summary>
    static Vector3 WhaleSurface(float z, float degrees)
    {
        float a = degrees * Mathf.Deg2Rad, w = Station(WhaleZ, WhaleW, z), h = Station(WhaleZ, WhaleH, z);
        float y = Mathf.Sin(a) * h;
        if (y < 0f) y *= 0.85f;
        else if (z > 5.5f) y *= Mathf.Lerp(1f, 0.8f, (z - 5.5f) / 2.7f);
        return new Vector3(Mathf.Cos(a) * w, y, z);
    }

    static Vector3 WhaleNormal(float z, float degrees)
    {
        Vector3 p = WhaleSurface(z, degrees);
        Vector3 along = WhaleSurface(z - 0.05f, degrees) - WhaleSurface(z + 0.05f, degrees);
        Vector3 round = WhaleSurface(z, degrees + 2f) - WhaleSurface(z, degrees - 2f);
        Vector3 n = Vector3.Cross(along, round).normalized;
        Vector3 outward = p - new Vector3(0f, 0f, z);
        return Vector3.Dot(n, outward) < 0f ? -n : n;
    }

    // Body parts: 0 back, 1 belly, 2 eyes, 3 dark plastic insides, then the bright plastics.
    const int PlasticFirst = 4;
    static readonly (string name, Color colour)[] Plastics =
    {
        ("Plastic red", new Color(0.85f, 0.12f, 0.1f)), ("Plastic blue", new Color(0.1f, 0.35f, 0.85f)), ("Plastic yellow", new Color(0.95f, 0.78f, 0.12f)),
        ("Plastic white", new Color(0.92f, 0.92f, 0.88f)), ("Plastic green", new Color(0.15f, 0.62f, 0.3f)), ("Plastic orange", new Color(0.95f, 0.45f, 0.1f)),
    };

    static void Whale()
    {
        var materials = new List<Material>
        {
            Lit("Whale back", new Color(0.16f, 0.2f, 0.25f), 0.05f, 0.55f), Lit("Whale belly", new Color(0.5f, 0.53f, 0.56f), 0.05f, 0.45f),
            Lit("Whale eye", new Color(0.02f, 0.02f, 0.03f), 0.2f, 0.95f), Lit("Plastic inside", new Color(0.05f, 0.05f, 0.06f), 0f, 0.4f),
        };
        foreach (var (name, colour) in Plastics) materials.Add(Lit(name, colour, 0f, 0.78f));
        int parts = materials.Count;
        var random = new System.Random(5);

        var body = new Kit(parts);
        var rings = new List<Vector3[]>();
        const int around = 28;
        for (float z = 8.2f; z > -3.01f; z -= 0.35f)
        {
            var ring = new Vector3[around];
            for (int j = 0; j < around; j++) ring[j] = WhaleSurface(z, j * 360f / around);
            rings.Add(ring);
        }
        body.Loft(rings, false, true, centre => centre.y < -0.3f ? 1 : 0);
        // A small dorsal fin far back.
        body.Use(0);
        body.Slab(new[] { V2(-1.3f, 1.2f), V2(-2.5f, 1.72f), V2(-2.9f, 0.95f) }, Vector3.zero, Vector3.forward, Vector3.up, 0.2f);
        body.Use(2);
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 at = WhaleSurface(5.7f, side > 0f ? -6f : 186f);
            body.Ellipsoid(at, new Vector3(0.1f, 0.12f, 0.16f), 5, 8);
        }
        // Plastic grown over it like barnacles: thickest on the head and chin, scattered down the back and round the flippers.
        var clusters = new (float z, float degrees, int count)[]
        {
            (7.3f, 90f, 16), (6.4f, 65f, 12), (6.4f, 115f, 12), (7.4f, 260f, 10), (6.6f, 285f, 10), (6.6f, 255f, 8),
            (4.6f, 215f, 9), (4.6f, 325f, 9), (3.0f, 90f, 10), (1.0f, 75f, 8), (1.2f, 105f, 7), (3.6f, 25f, 7), (3.6f, 155f, 7), (-1.6f, 90f, 6),
        };
        foreach (var (z, degrees, count) in clusters)
            for (int k = 0; k < count; k++)
            {
                float bz = z + Next(random, -0.7f, 0.7f), bd = degrees + Next(random, -14f, 14f);
                if (bz > 8f || bz < -2.9f) continue;
                Barnacle(body, WhaleSurface(bz, bd), WhaleNormal(bz, bd), Next(random, 0.07f, 0.17f), random);
            }
        Mesh bodyMesh = body.Save(Root + "/Meshes/Whale body.asset");

        // The tail stock, from just inside the body back to the flukes.
        var tail = new Kit(parts);
        float[] tz = { 0.6f, 0f, -1.5f, -3f, -4.2f, -4.8f };
        float[] tw = { 1.0f, 1.0f, 0.72f, 0.4f, 0.24f, 0.2f };
        float[] th = { 1.0f, 1.0f, 0.82f, 0.52f, 0.3f, 0.22f };
        rings = new List<Vector3[]>();
        for (int i = 0; i < tz.Length; i++)
        {
            var ring = new Vector3[around];
            for (int j = 0; j < around; j++)
            {
                float a = j * Mathf.PI * 2f / around, y = Mathf.Sin(a) * th[i];
                ring[j] = new Vector3(Mathf.Cos(a) * tw[i], y < 0f ? y * 0.85f : y, tz[i]);
            }
            rings.Add(ring);
        }
        tail.Loft(rings, true, true, centre => centre.y < -0.2f ? 1 : 0);
        for (int k = 0; k < 6; k++)
        {
            float a = Next(random, 50f, 130f) * Mathf.Deg2Rad, at = Next(random, -2.6f, -0.6f);
            float w = Station(new[] { 0f, -1.5f, -3f }, new[] { 1f, 0.72f, 0.4f }, at), h = Station(new[] { 0f, -1.5f, -3f }, new[] { 1f, 0.82f, 0.52f }, at);
            Barnacle(tail, new Vector3(Mathf.Cos(a) * w, Mathf.Sin(a) * h, at), new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), Next(random, 0.06f, 0.12f), random);
        }
        Mesh tailMesh = tail.Save(Root + "/Meshes/Whale tail.asset");

        // Flukes: wide and swept, notched in the middle (outline in x, z).
        var flukes = new Kit(parts);
        var half = new[] { V2(0f, 0.3f), V2(1.2f, -0.25f), V2(2.6f, -1.05f), V2(3.05f, -1.6f), V2(2.2f, -1.45f), V2(1.0f, -1.2f) };
        var outline = new List<Vector2>(half);
        outline.Add(V2(0f, -0.88f));
        for (int i = half.Length - 1; i >= 0; i--) if (half[i].x > 0f) outline.Add(V2(-half[i].x, half[i].y));
        flukes.Slab(outline, Vector3.zero, Vector3.right, Vector3.forward, 0.16f);
        Mesh flukesMesh = flukes.Save(Root + "/Meshes/Whale flukes.asset");

        // Long flippers, each a mirror of the other, crusted along their leading edge.
        Mesh Flipper(float side)
        {
            var kit = new Kit(parts);
            var shape = new[] { V2(0f, 0.45f), V2(1.5f, 0.22f), V2(3.2f, -0.38f), V2(4.0f, -0.9f), V2(3.6f, -1.02f), V2(2.0f, -0.62f), V2(0.6f, -0.48f), V2(0f, -0.42f) };
            var mirrored = new List<Vector2>();
            foreach (var p in shape) mirrored.Add(new Vector2(p.x * side, p.y));
            kit.Slab(mirrored, Vector3.zero, Vector3.right, Vector3.forward, 0.18f);
            for (int k = 0; k < 9; k++)
            {
                float x = Next(random, 0.6f, 3.2f);
                float edge = Mathf.Lerp(0.4f, -0.4f, x / 3.2f);
                Barnacle(kit, new Vector3(x * side, 0.08f, edge - Next(random, 0.02f, 0.18f)), Vector3.up, Next(random, 0.05f, 0.1f), random);
            }
            return kit.Save(Root + "/Meshes/Whale flipper " + (side > 0f ? "R" : "L") + ".asset");
        }
        Mesh right = Flipper(1f), left = Flipper(-1f);

        var mats = materials.ToArray();
        var root = new GameObject("Plastic whale");
        root.AddComponent<PlasticWhale>();
        Part(root.transform, "Body", bodyMesh, mats, Vector3.zero, Quaternion.identity, true);
        var tailPart = Part(root.transform, "Tail", tailMesh, mats, new Vector3(0f, 0f, -3f), Quaternion.identity, true);
        Part(tailPart, "Flukes", flukesMesh, mats, new Vector3(0f, 0f, -4.6f), Quaternion.identity, true);
        Part(root.transform, "Flipper R", right, mats, new Vector3(1.35f, -0.85f, 4.2f), Quaternion.Euler(0f, 0f, -25f), true);
        Part(root.transform, "Flipper L", left, mats, new Vector3(-1.35f, -0.85f, 4.2f), Quaternion.Euler(0f, 0f, 25f), true);
        SavePrefab(root, WhalePrefab);
    }

    /// <summary>
    /// One plastic "barnacle": most are ridged cones of jagged plates round a dark hole, the rest bottle caps, each in a
    /// bright plastic colour, set into the surface along its normal.
    /// </summary>
    static void Barnacle(Kit kit, Vector3 at, Vector3 normal, float size, System.Random random)
    {
        Quaternion frame = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Next(random, 0f, 360f), 0f);
        kit.Use(PlasticFirst + random.Next(Plastics.Length));
        Vector3 Point(float radius, float angle, float height) => at + frame * new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);
        if (random.NextDouble() < 0.7)
        {
            const int sides = 7;
            float height = size * Next(random, 0.7f, 1.3f), top = size * 0.5f;
            var rings = new List<Vector3[]>();
            foreach (var (radius, y, jag) in new[] { (size, -0.03f, 0f), (size * 0.78f, height * 0.55f, 0.14f), (top, height, 0.06f) })
            {
                var ring = new Vector3[sides * 2];
                for (int j = 0; j < ring.Length; j++)
                {
                    float a = j * Mathf.PI / sides;
                    ring[j] = Point(radius * (1f + (j % 2 == 0 ? jag : -jag)), a, y);
                }
                rings.Add(ring);
            }
            kit.Loft(rings, false, false);
            var hole = new Vector3[sides * 2];
            for (int j = 0; j < hole.Length; j++) hole[j] = Point(top * 0.9f, j * Mathf.PI / sides, height * 0.85f);
            kit.Use(3);
            kit.Fan(at + normal * (height * 0.85f), hole, normal);
        }
        else
        {
            // A ribbed bottle cap.
            const int ribs = 18;
            float height = size * 0.5f;
            var rings = new List<Vector3[]>();
            foreach (float y in new[] { -0.03f, height })
            {
                var ring = new Vector3[ribs];
                for (int j = 0; j < ribs; j++) ring[j] = Point(size * (j % 2 == 0 ? 1.05f : 0.97f), j * Mathf.PI * 2f / ribs, y);
                rings.Add(ring);
            }
            kit.Loft(rings, false, true);
        }
    }

    // ---------- Shared ----------

    static Vector2 V2(float x, float y) => new Vector2(x, y);
    static float Next(System.Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);

    /// <summary>Loads the URP Lit material at Materials/name, or makes it, and sets its look.</summary>
    static Material Lit(string name, Color colour, float metallic, float smoothness, Color? glow = null, bool clear = false)
    {
        string path = Root + "/Materials/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        if (glow.HasValue)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", glow.Value);
            // With no GI flags, Unity drops the keyword again when the material is next validated.
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        if (clear)
        {
            // See-through plastic, drawn from both sides, as the robot's camouflage material is set up.
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_Cull", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", 1f);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("DepthOnly", false);
            material.SetShaderPassEnabled("SHADOWCASTER", false);
            material.SetShaderPassEnabled("MOTIONVECTORS", false);
        }
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);
        return material;
    }

    static Transform Part(Transform parent, string name, Mesh mesh, Material[] materials, Vector3 at, Quaternion rotation, bool shadows)
    {
        var part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.transform.SetLocalPositionAndRotation(at, rotation);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return part.transform;
    }

    static void SavePrefab(GameObject root, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
        UnityEngine.Object.DestroyImmediate(root);
        if (!saved) throw new Exception("Couldn't save " + path);
    }

    /// <summary>Builds a mesh in parts (one per material) from tubes, ellipsoids, flat slabs and ribbons.</summary>
    sealed class Kit
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<int>[] parts;
        int part;

        public Kit(int materials)
        {
            parts = new List<int>[materials];
            for (int i = 0; i < materials; i++) parts[i] = new List<int>();
        }

        public void Use(int material) => part = material;

        int Add(Vector3 v)
        {
            vertices.Add(v);
            return vertices.Count - 1;
        }

        void Tri(int into, int a, int b, int c)
        {
            if (Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).sqrMagnitude < 1e-18f) return;
            parts[into].Add(a);
            parts[into].Add(b);
            parts[into].Add(c);
        }

        Vector3 Normal(int a, int b, int c) => Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);

        /// <summary>
        /// Joins rings of points (each going round the same number of times) into a tube with its faces outward, and closes
        /// an open end with a fan if asked. A ring may shrink to a point. Each face's part can be chosen from its centre.
        /// </summary>
        public void Loft(IList<Vector3[]> rings, bool capStart, bool capEnd, Func<Vector3, int> material = null)
        {
            int n = rings[0].Length;
            var index = new int[rings.Count][];
            var centres = new Vector3[rings.Count];
            for (int r = 0; r < rings.Count; r++)
            {
                index[r] = new int[n];
                for (int j = 0; j < n; j++)
                {
                    index[r][j] = Add(rings[r][j]);
                    centres[r] += rings[r][j] / n;
                }
            }
            var faces = new List<(int part, int a, int b, int c)>();
            float outward = 0f;
            for (int r = 0; r + 1 < rings.Count; r++)
            {
                Vector3 axis = (centres[r] + centres[r + 1]) * 0.5f;
                for (int j = 0; j < n; j++)
                {
                    int k = (j + 1) % n;
                    int a = index[r][j], b = index[r + 1][j], c = index[r + 1][k], d = index[r][k];
                    foreach (var (x, y, z) in new[] { (a, b, c), (a, c, d) })
                    {
                        Vector3 centre = (vertices[x] + vertices[y] + vertices[z]) / 3f;
                        outward += Vector3.Dot(Normal(x, y, z), centre - axis);
                        faces.Add((material != null ? material(centre) : part, x, y, z));
                    }
                }
            }
            bool flip = outward < 0f;
            foreach (var (into, a, b, c) in faces)
                if (flip) Tri(into, a, c, b);
                else Tri(into, a, b, c);
            if (capStart) Cap(index[0], centres[0], centres[0] - centres[Mathf.Min(1, rings.Count - 1)], material);
            if (capEnd) Cap(index[rings.Count - 1], centres[rings.Count - 1], centres[rings.Count - 1] - centres[Mathf.Max(0, rings.Count - 2)], material);
        }

        void Cap(int[] ring, Vector3 centre, Vector3 facing, Func<Vector3, int> material)
        {
            var copy = new Vector3[ring.Length];
            for (int j = 0; j < ring.Length; j++) copy[j] = vertices[ring[j]];
            int saved = part;
            if (material != null) part = material(centre);
            Fan(centre, copy, facing);
            part = saved;
        }

        /// <summary>A flat fan from a centre out to a ring of points, facing the given way.</summary>
        public void Fan(Vector3 centre, Vector3[] ring, Vector3 facing)
        {
            int middle = Add(centre);
            var index = new int[ring.Length];
            for (int j = 0; j < ring.Length; j++) index[j] = Add(ring[j]);
            float sign = 0f;
            for (int j = 0; j < ring.Length; j++) sign += Vector3.Dot(Normal(middle, index[j], index[(j + 1) % ring.Length]), facing);
            for (int j = 0; j < ring.Length; j++)
            {
                int k = (j + 1) % ring.Length;
                if (sign >= 0f) Tri(part, middle, index[j], index[k]);
                else Tri(part, middle, index[k], index[j]);
            }
        }

        /// <summary>An ellipsoid in rings from top to bottom, optionally reshaped point by point.</summary>
        public void Ellipsoid(Vector3 centre, Vector3 radii, int rings, int segments, Func<Vector3, Vector3> reshape = null, Func<Vector3, int> material = null)
        {
            var all = new List<Vector3[]>();
            for (int r = 0; r <= rings; r++)
            {
                float phi = Mathf.PI * r / rings;
                var ring = new Vector3[segments];
                for (int j = 0; j < segments; j++)
                {
                    float a = j * Mathf.PI * 2f / segments;
                    var p = new Vector3(Mathf.Cos(a) * Mathf.Sin(phi) * radii.x, Mathf.Cos(phi) * radii.y, Mathf.Sin(a) * Mathf.Sin(phi) * radii.z);
                    if (reshape != null) p = reshape(p);
                    ring[j] = centre + p;
                }
                all.Add(ring);
            }
            Func<Vector3, int> pick = material != null ? (c => material(c - centre)) : null;
            Loft(all, false, false, pick);
        }

        /// <summary>A tapering round tube from one point to another.</summary>
        public void Tube(Vector3 from, Vector3 to, float startRadius, float endRadius, int segments, bool capStart, bool capEnd)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 other = Vector3.Cross(axis, side);
            var rings = new List<Vector3[]>();
            foreach (var (at, radius) in new[] { (from, startRadius), (to, endRadius) })
            {
                var ring = new Vector3[segments];
                for (int j = 0; j < segments; j++)
                {
                    float a = j * Mathf.PI * 2f / segments;
                    ring[j] = at + (side * Mathf.Cos(a) + other * Mathf.Sin(a)) * radius;
                }
                rings.Add(ring);
            }
            Loft(rings, capStart, capEnd);
        }

        /// <summary>A flat shape with some thickness: an outline (any simple polygon) in the plane of u and v.</summary>
        public void Slab(IList<Vector2> outline, Vector3 origin, Vector3 u, Vector3 v, float thickness)
        {
            Vector3 normal = Vector3.Cross(u, v).normalized;
            int count = outline.Count;
            var points = new Vector3[count];
            for (int i = 0; i < count; i++) points[i] = origin + u * outline[i].x + v * outline[i].y;
            var top = new int[count];
            var bottom = new int[count];
            for (int i = 0; i < count; i++)
            {
                top[i] = Add(points[i] + normal * (thickness * 0.5f));
                bottom[i] = Add(points[i] - normal * (thickness * 0.5f));
            }
            foreach (var (a, b, c) in Triangulate(outline))
            {
                bool up = Vector3.Dot(Normal(top[a], top[b], top[c]), normal) > 0f;
                if (up) { Tri(part, top[a], top[b], top[c]); Tri(part, bottom[a], bottom[c], bottom[b]); }
                else { Tri(part, top[a], top[c], top[b]); Tri(part, bottom[a], bottom[b], bottom[c]); }
            }
            // The edges, with their own corners so they shade flat.
            Vector3 middle = Vector3.zero;
            foreach (var p in points) middle += p / count;
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                int a = Add(points[i] + normal * (thickness * 0.5f)), b = Add(points[j] + normal * (thickness * 0.5f));
                int c = Add(points[j] - normal * (thickness * 0.5f)), d = Add(points[i] - normal * (thickness * 0.5f));
                Vector3 edge = points[j] - points[i];
                Vector3 out1 = Vector3.Cross(edge, normal);
                if (Vector3.Dot(out1, (points[i] + points[j]) * 0.5f - middle) < 0f) out1 = -out1;
                if (Vector3.Dot(Normal(a, b, c), out1) > 0f) { Tri(part, a, b, c); Tri(part, a, c, d); }
                else { Tri(part, a, c, b); Tri(part, a, d, c); }
            }
        }

        /// <summary>A flat strip along a line, the given width across it at each point; seen from both sides by its material.</summary>
        public void Ribbon(IList<Vector3> line, IList<Vector3> across, Func<int, float> width)
        {
            int previousA = -1, previousB = -1;
            for (int i = 0; i < line.Count; i++)
            {
                float w = width(i) * 0.5f;
                int a = Add(line[i] - across[i] * w), b = Add(line[i] + across[i] * w);
                if (previousA >= 0)
                {
                    Tri(part, previousA, previousB, b);
                    Tri(part, previousA, b, a);
                }
                previousA = a;
                previousB = b;
            }
        }

        /// <summary>Ear clipping: triangles (as outline indices) covering a simple polygon of either winding.</summary>
        static List<(int, int, int)> Triangulate(IList<Vector2> outline)
        {
            var left = new List<int>();
            for (int i = 0; i < outline.Count; i++) left.Add(i);
            float area = 0f;
            for (int i = 0; i < outline.Count; i++)
            {
                Vector2 p = outline[i], q = outline[(i + 1) % outline.Count];
                area += p.x * q.y - q.x * p.y;
            }
            float turn = Mathf.Sign(area);
            var triangles = new List<(int, int, int)>();
            int guard = 0;
            while (left.Count > 3 && guard++ < 1000)
            {
                bool clipped = false;
                for (int i = 0; i < left.Count; i++)
                {
                    int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                    Vector2 pa = outline[a], pb = outline[b], pc = outline[c];
                    float cross = (pb.x - pa.x) * (pc.y - pa.y) - (pb.y - pa.y) * (pc.x - pa.x);
                    if (cross * turn <= 0f) continue;
                    bool inside = false;
                    foreach (int o in left)
                    {
                        if (o == a || o == b || o == c) continue;
                        if (InTriangle(outline[o], pa, pb, pc)) { inside = true; break; }
                    }
                    if (inside) continue;
                    triangles.Add((a, b, c));
                    left.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (left.Count == 3) triangles.Add((left[0], left[1], left[2]));
            return triangles;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool negative = d1 < 0f || d2 < 0f || d3 < 0f, positive = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(negative && positive);
        }

        /// <summary>Saves (or updates) the mesh asset; flat-shaded if asked, each face with its own corners.</summary>
        public Mesh Save(string path, bool flat = false)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh();
                AssetDatabase.CreateAsset(mesh, path);
            }
            mesh.Clear();
            mesh.name = Path.GetFileNameWithoutExtension(path);
            List<Vector3> points = vertices;
            List<int>[] triangles = parts;
            if (flat)
            {
                points = new List<Vector3>();
                triangles = new List<int>[parts.Length];
                for (int p = 0; p < parts.Length; p++)
                {
                    triangles[p] = new List<int>();
                    foreach (int i in parts[p])
                    {
                        triangles[p].Add(points.Count);
                        points.Add(vertices[i]);
                    }
                }
            }
            mesh.indexFormat = points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(points);
            mesh.subMeshCount = triangles.Length;
            for (int p = 0; p < triangles.Length; p++) mesh.SetTriangles(triangles[p], p, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }
    }
}
