using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Low Signal > City > Set up roaming fish and blueprint caches fills an open UnderwaterCity with:
///  - five RoamingFish on patrol routes (Roaming fish.prefab, the Arapaima model with a darker skin and glowing eyes):
///    one swimming back and forth along each of the four outer avenues and one circling the fountain plaza;
///  - five BlueprintCaches (Blueprint cache.prefab, placeholder crates) for the sonar to find: in the corner shop, in
///    the transit waiting room, on the municipal offices' roof, in an alley and in the fountain basin;
///  - a BlueprintTracker and an AbilityUnlockOnArrival that unlocks CAMO, and PowerFailure on the city's player so a
///    bite that empties the battery ends in SIGNAL LOST.
/// It also builds those prefabs and their materials, a fish-space copy of the Arapaima mesh for FishSwimMotion to bend,
/// and adds Camouflage (with its cloak material) to Player.prefab. Everything goes under one root object; move route
/// points and caches freely afterwards. It refuses to run twice: delete the root object to start again.
/// </summary>
public static class RoamingFishSetup
{
    const string ScenePath = "Assets/_LowSignal/Scenes/UnderwaterCity.unity";
    const string RootName = "07 - Roaming fish and blueprint caches";
    const string FishFolder = "Assets/_LowSignal/Characters/Arapaima";
    const string FishModelPath = FishFolder + "/arapima.fbx";
    const string FishTexturePath = FishFolder + "/Material.001 Base Color.png";
    const string FishMeshPath = FishFolder + "/Roaming fish body.asset";
    const string FishMaterialPath = FishFolder + "/Roaming fish.mat";
    const string EyeMaterialPath = FishFolder + "/Roaming fish eyes.mat";
    const string FishPrefabPath = FishFolder + "/Roaming fish.prefab";
    const string CacheFolder = "Assets/_LowSignal/Items/Blueprint cache";
    const string CacheShellPath = CacheFolder + "/Blueprint cache shell.mat";
    const string CacheScreenPath = CacheFolder + "/Blueprint cache screen.mat";
    const string CachePrefabPath = CacheFolder + "/Blueprint cache.prefab";
    const string CloakMaterialPath = "Assets/_LowSignal/Characters/Robot/Effects/Camouflage.mat";
    const string PlayerPrefabPath = "Assets/_LowSignal/Characters/Robot/Player.prefab";
    const float FishLength = 5.5f;

    struct Patrol
    {
        public string Name;
        public bool Loop;
        public int Start;
        public Vector3[] Points;
    }

    struct CacheSpot
    {
        public string Name;
        public Vector3 Spot;
        public float Yaw;
    }

    // Avenues run along the street centres (x or z = ±108), above the 8 m street lights; the plaza fish circles the
    // fountain over the roundabout's roadway. Heights vary so the fish rise and dip as they go.
    static Patrol[] Patrols()
    {
        float[] along = { -170f, -108f, -54f, 0f, 54f, 108f, 170f };
        Vector3[] Avenue(bool northSouth, float offset, float[] heights)
        {
            var points = new Vector3[along.Length];
            for (int i = 0; i < along.Length; i++)
                points[i] = northSouth ? new Vector3(offset, heights[i], along[i]) : new Vector3(along[i], heights[i], offset);
            return points;
        }
        var circle = new Vector3[10];
        for (int i = 0; i < circle.Length; i++)
        {
            float angle = i * Mathf.PI * 2f / circle.Length;
            circle[i] = new Vector3(Mathf.Cos(angle) * 28f, 14f + (i % 2 == 0 ? 1.5f : -1.5f), Mathf.Sin(angle) * 28f);
        }
        return new[]
        {
            // The robot starts at the south end of the central avenue: the south avenue fish crosses its path first.
            new Patrol { Name = "South avenue", Start = 5, Points = Avenue(false, -108f, new[] { 12f, 15f, 11f, 14f, 17f, 12f, 14f }) },
            new Patrol { Name = "North avenue", Start = 1, Points = Avenue(false, 108f, new[] { 14f, 18f, 13f, 16f, 12f, 17f, 15f }) },
            new Patrol { Name = "West avenue", Start = 3, Points = Avenue(true, -108f, new[] { 16f, 12f, 18f, 14f, 20f, 13f, 16f }) },
            new Patrol { Name = "East avenue", Start = 4, Points = Avenue(true, 108f, new[] { 13f, 17f, 12f, 19f, 14f, 16f, 12f }) },
            new Patrol { Name = "Fountain plaza", Loop = true, Start = 0, Points = circle },
        };
    }

    // Spots to drop each cache onto, looked for straight down from above (the building's floor or roof, or the ground).
    static readonly CacheSpot[] Caches =
    {
        new CacheSpot { Name = "corner shop", Spot = new Vector3(-44f, 6f, -20f), Yaw = 200f },
        new CacheSpot { Name = "transit waiting room", Spot = new Vector3(28f, 6f, 74f), Yaw = 20f },
        new CacheSpot { Name = "municipal offices roof", Spot = new Vector3(-48f, 90f, 30f), Yaw = 140f },
        new CacheSpot { Name = "southeast alley", Spot = new Vector3(54f, 6f, -54f), Yaw = 90f },
        new CacheSpot { Name = "fountain basin", Spot = new Vector3(5f, 20f, 0f), Yaw = 270f },
    };

    [MenuItem("Low Signal/City/Set up roaming fish and blueprint caches")]
    static void SetUpFromMenu() => Build(false);

    /// <summary>Batch entry: opens the city, (re)builds everything and saves.</summary>
    public static void BuildBatch()
    {
        try
        {
            EditorSceneManager.OpenScene(ScenePath);
            Build(true);
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            foreach (string path in new[] { EyeMaterialPath, CacheScreenPath })
            {
                var glowing = AssetDatabase.LoadAssetAtPath<Material>(path);
                Debug.Log("GLOW_MATERIAL: " + path + " emission " + (glowing.IsKeywordEnabled("_EMISSION") ? "on" : "OFF"));
                if (!glowing.IsKeywordEnabled("_EMISSION")) throw new Exception(path + " lost its emission.");
            }
            Debug.Log("ROAMING_FISH_SETUP_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorApplication.Exit(1);
        }
    }

    public static void Build(bool replace)
    {
        if (SceneManager.GetActiveScene().path != ScenePath) throw new Exception("Open the UnderwaterCity first.");
        GameObject existing = GameObject.Find(RootName);
        if (existing != null)
        {
            if (!replace) throw new Exception("The city already has its roaming fish and blueprint caches; edit them under " + RootName + ".");
            Undo.DestroyObjectImmediate(existing);
        }
        GameObject fishPrefab = BuildFishPrefab();
        GameObject cachePrefab = BuildCachePrefab();
        AddCamouflageToPlayer();
        Physics.SyncTransforms();

        var root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Set up roaming fish and blueprint caches");
        var objective = Node("Blueprint recovery and CAMO unlock", root, Vector3.zero);
        objective.gameObject.AddComponent<BlueprintTracker>();
        objective.gameObject.AddComponent<AbilityUnlockOnArrival>();

        Transform fishGroup = Node("Roaming fish", root, Vector3.zero);
        Transform routes = Node("Patrol routes", root, Vector3.zero);
        foreach (Patrol patrol in Patrols())
        {
            Transform route = Node("Route - " + patrol.Name, routes, patrol.Points[0]);
            for (int i = 0; i < patrol.Points.Length; i++) Node("Point " + (i + 1).ToString("00"), route, patrol.Points[i]);
            var fish = (GameObject)PrefabUtility.InstantiatePrefab(fishPrefab, fishGroup);
            fish.name = "Fish - " + patrol.Name;
            int start = Mathf.Clamp(patrol.Start, 0, patrol.Points.Length - 1);
            int next = start + 1 < patrol.Points.Length ? start + 1 : patrol.Loop ? 0 : start - 1;
            fish.transform.position = patrol.Points[start];
            fish.transform.rotation = Quaternion.LookRotation(patrol.Points[next] - patrol.Points[start]);
            var brain = fish.GetComponent<RoamingFish>();
            brain.route = route;
            brain.loop = patrol.Loop;
            brain.startPoint = next;
        }

        Transform cacheGroup = Node("Blueprint caches", root, Vector3.zero);
        for (int i = 0; i < Caches.Length; i++)
        {
            Vector3 spot = FindCacheSpot(Caches[i].Spot);
            var cache = (GameObject)PrefabUtility.InstantiatePrefab(cachePrefab, cacheGroup);
            cache.name = "Blueprint cache " + (i + 1) + " - " + Caches[i].Name;
            cache.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, Caches[i].Yaw, 0f));
            var data = new SerializedObject(cache.GetComponent<BlueprintCache>());
            data.FindProperty("blueprintName").stringValue = "Blueprint " + (i + 1);
            data.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("BLUEPRINT_CACHE: " + cache.name + " at " + spot);
        }

        var player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        if (player == null) throw new Exception("The UnderwaterCity has no player.");
        if (player.GetComponent<PowerFailure>() == null) Undo.AddComponent<PowerFailure>(player.gameObject);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root.gameObject;
    }

    static Transform Node(string name, Transform parent, Vector3 position)
    {
        var node = new GameObject(name).transform;
        node.SetParent(parent, false);
        node.position = position;
        return node;
    }

    /// <summary>The first surface below the spot with room for a cache, searching outward if the spot is taken.</summary>
    static Vector3 FindCacheSpot(Vector3 above)
    {
        for (int i = 0; i < 200; i++)
        {
            float angle = i * 2.4f, radius = Mathf.Sqrt(i) * 0.6f;
            Vector3 from = above + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (Vector3.Angle(hit.normal, Vector3.up) > 20f) continue;
            Vector3 spot = hit.point + Vector3.up * 0.02f;
            // Room for the crate, and for the robot to reach it.
            if (Physics.CheckBox(spot + Vector3.up * 0.45f, new Vector3(0.55f, 0.35f, 0.55f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.CheckSphere(spot + Vector3.up * 1.4f, 0.6f, ~0, QueryTriggerInteraction.Ignore)) continue;
            return spot;
        }
        throw new Exception("No room for a blueprint cache near " + above);
    }

    // ---------- Fish ----------

    static GameObject BuildFishPrefab()
    {
        Mesh body = BuildFishMesh();
        Material skin = LitMaterial(FishMaterialPath, new Color(0.6f, 0.64f, 0.64f), 0f, 0.3f);
        skin.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FishTexturePath));
        EditorUtility.SetDirty(skin);
        Material eyes = LitMaterial(EyeMaterialPath, Color.black, 0f, 0.9f);
        Glow(eyes, new Color(0.3f, 0.95f, 0.85f) * 2f);

        var root = new GameObject("Roaming fish");
        try
        {
            var visual = new GameObject("Body");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = Vector3.one * FishLength;
            visual.AddComponent<MeshFilter>().sharedMesh = body;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = skin;

            // Eyes sit just behind the snout, either side of the head (which is below the middle: the fins are tall).
            var eyeRenderers = new Renderer[2];
            for (int side = 0; side < 2; side++)
            {
                var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eye.name = side == 0 ? "Eye left" : "Eye right";
                UnityEngine.Object.DestroyImmediate(eye.GetComponent<Collider>());
                eye.transform.SetParent(root.transform, false);
                eye.transform.localPosition = new Vector3((side == 0 ? -1f : 1f) * 0.055f, -0.08f, 0.4f) * FishLength;
                eye.transform.localScale = Vector3.one * 0.03f * FishLength;
                eyeRenderers[side] = eye.GetComponent<Renderer>();
                eyeRenderers[side].sharedMaterial = eyes;
                eyeRenderers[side].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var glow = new GameObject("Eye glow").AddComponent<Light>();
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, -0.05f, 0.55f) * FishLength;
            glow.type = LightType.Point;
            glow.range = 7f;
            glow.intensity = 1.5f;
            glow.shadows = LightShadows.None;

            var brain = root.AddComponent<RoamingFish>();
            var data = new SerializedObject(brain);
            data.FindProperty("bodyLength").floatValue = FishLength;
            data.ApplyModifiedPropertiesWithoutUndo();
            var motion = root.AddComponent<FishSwimMotion>();
            var look = new SerializedObject(motion);
            look.FindProperty("body").objectReferenceValue = visual.GetComponent<MeshFilter>();
            SerializedProperty eyeList = look.FindProperty("eyes");
            eyeList.arraySize = eyeRenderers.Length;
            for (int i = 0; i < eyeRenderers.Length; i++) eyeList.GetArrayElementAtIndex(i).objectReferenceValue = eyeRenderers[i];
            look.FindProperty("eyeLight").objectReferenceValue = glow;
            look.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, FishPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// A copy of the Arapaima mesh in fish space, for FishSwimMotion to bend: long axis along +Z with the head
    /// forward, one unit long and centred.
    /// </summary>
    static Mesh BuildFishMesh()
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(FishModelPath);
        bool wasReadable = importer.isReadable;
        if (!wasReadable)
        {
            // The model isn't kept readable; open it up just long enough to copy it.
            importer.isReadable = true;
            importer.SaveAndReimport();
        }
        try
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FishModelPath);
            var combine = new List<CombineInstance>();
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null)
                    combine.Add(new CombineInstance { mesh = filter.sharedMesh, transform = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix });
            if (combine.Count == 0) throw new Exception("The Arapaima model has no meshes.");
            var mesh = new Mesh { name = "Roaming fish body", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            Bounds bounds = mesh.bounds;
            Vector3 size = bounds.size;
            // Lay the longest side along Z. The Arapaima is modelled that way already, head towards +Z.
            Quaternion lay = size.x > size.z && size.x > size.y ? Quaternion.Euler(0f, 90f, 0f)
                : size.y > size.z ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            float scale = 1f / Mathf.Max(size.x, size.y, size.z);
            Vector3[] vertices = mesh.vertices, normals = mesh.normals;
            Vector4[] tangents = mesh.tangents;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = lay * (vertices[i] - bounds.center) * scale;
                if (i < normals.Length) normals[i] = lay * normals[i];
                if (i < tangents.Length)
                {
                    Vector3 t = lay * new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                    tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
                }
            }
            mesh.vertices = vertices;
            if (normals.Length == vertices.Length) mesh.normals = normals; else mesh.RecalculateNormals();
            if (tangents.Length == vertices.Length) mesh.tangents = tangents;
            mesh.RecalculateBounds();
            Debug.Log("FISH_MESH: " + vertices.Length + " vertices; source size " + size + "; laid out " + mesh.bounds.size);

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(FishMeshPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, FishMeshPath);
                return mesh;
            }
            // Keep the asset (and its GUID) and replace its contents.
            EditorUtility.CopySerialized(mesh, existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        finally
        {
            if (!wasReadable)
            {
                importer.isReadable = false;
                importer.SaveAndReimport();
            }
        }
    }

    // ---------- Blueprint cache ----------

    static GameObject BuildCachePrefab()
    {
        if (!AssetDatabase.IsValidFolder(CacheFolder)) AssetDatabase.CreateFolder("Assets/_LowSignal/Items", "Blueprint cache");
        Material shell = LitMaterial(CacheShellPath, new Color(0.11f, 0.13f, 0.15f), 0.6f, 0.5f);
        Material screen = LitMaterial(CacheScreenPath, new Color(0.02f, 0.07f, 0.09f), 0f, 0.85f);
        Glow(screen, new Color(0.15f, 0.88f, 1f));

        var root = new GameObject("Blueprint cache");
        try
        {
            GameObject Part(PrimitiveType shape, string name, Vector3 position, Vector3 scale, Material material, bool solid)
            {
                var part = GameObject.CreatePrimitive(shape);
                part.name = name;
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = position;
                part.transform.localScale = scale;
                part.GetComponent<Renderer>().sharedMaterial = material;
                if (!solid) UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
                return part;
            }
            // Placeholder art: a rugged data crate with a screen on its front and a status lamp on top.
            Part(PrimitiveType.Cube, "Crate", new Vector3(0f, 0.3f, 0f), new Vector3(0.9f, 0.6f, 0.6f), shell, true);
            Part(PrimitiveType.Cube, "Lid rim", new Vector3(0f, 0.62f, 0f), new Vector3(0.96f, 0.06f, 0.66f), shell, false);
            GameObject face = Part(PrimitiveType.Cube, "Screen", new Vector3(0f, 0.34f, -0.305f), new Vector3(0.56f, 0.28f, 0.02f), screen, false);
            GameObject lampTop = Part(PrimitiveType.Sphere, "Status lamp", new Vector3(0.32f, 0.68f, -0.18f), Vector3.one * 0.09f, screen, false);
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(0f, 0.75f, -0.6f);
            lamp.type = LightType.Point;
            lamp.color = new Color(0.15f, 0.88f, 1f);
            lamp.range = 4.5f;
            lamp.intensity = 1.5f;
            lamp.shadows = LightShadows.None;

            var cache = root.AddComponent<BlueprintCache>();
            var data = new SerializedObject(cache);
            SerializedProperty glowing = data.FindProperty("glowParts");
            glowing.arraySize = 2;
            glowing.GetArrayElementAtIndex(0).objectReferenceValue = face.GetComponent<Renderer>();
            glowing.GetArrayElementAtIndex(1).objectReferenceValue = lampTop.GetComponent<Renderer>();
            data.FindProperty("lamp").objectReferenceValue = lamp;
            data.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, CachePrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    // ---------- Camouflage ----------

    static void AddCamouflageToPlayer()
    {
        var cloak = AssetDatabase.LoadAssetAtPath<Material>(CloakMaterialPath);
        if (cloak == null)
        {
            cloak = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Camouflage" };
            AssetDatabase.CreateAsset(cloak, CloakMaterialPath);
        }
        Camouflage.MakeTransparent(cloak);
        cloak.SetColor("_BaseColor", new Color(0.6f, 0.9f, 0.95f, 0.2f));
        cloak.SetFloat("_Smoothness", 0.85f);
        EditorUtility.SetDirty(cloak);

        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            var camouflage = player.GetComponent<Camouflage>();
            if (camouflage == null) camouflage = player.AddComponent<Camouflage>();
            var data = new SerializedObject(camouflage);
            data.FindProperty("cloakMaterial").objectReferenceValue = cloak;
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(player);
        }
    }

    // ---------- Materials ----------

    /// <summary>Loads the URP Lit material at the path, or makes it, and sets its colour and finish.</summary>
    static Material LitMaterial(string path, Color colour, float metallic, float smoothness)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void Glow(Material material, Color emission)
    {
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emission);
        // As ShallowsCrashSite does: with no GI flags, Unity drops the keyword again when the material is next validated.
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(material);
    }
}
