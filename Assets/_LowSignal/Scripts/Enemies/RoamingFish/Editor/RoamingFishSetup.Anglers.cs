using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// The angler fish and the two looks of blueprint collectible, for RoamingFishSetup. Their meshes come from the Blender
// models (Characters/Angler/Blender~/angler_and_lures.py exports the FBX files), baked into mesh assets the right way
// round and to size; run the Blender script again, then this setup, to change them.
public static partial class RoamingFishSetup
{
    const string AnglerFolder = "Assets/_LowSignal/Characters/Angler";
    const string AnglerModelPath = AnglerFolder + "/Angler fish.fbx";
    const string AnglerPrefabPath = AnglerFolder + "/Angler fish.prefab";
    const string AnglerMeshFolder = AnglerFolder + "/Meshes";
    const string AnglerSkinPath = AnglerFolder + "/Angler skin.mat";
    const string AnglerTeethPath = AnglerFolder + "/Angler teeth.mat";
    const string AnglerEyePath = AnglerFolder + "/Angler eye.mat";
    const string LureBulbPath = AnglerFolder + "/Lure bulb.mat";
    const string LureHaloPath = AnglerFolder + "/Lure halo.mat";
    const string BeaconModelPath = CacheFolder + "/Lure beacon.fbx";
    const string BeaconPrefabPath = CacheFolder + "/Lure beacon.prefab";
    const string CaseModelPath = CacheFolder + "/Data case.fbx";
    const string CasePrefabPath = CacheFolder + "/Data case.prefab";
    const string CacheMeshFolder = CacheFolder + "/Meshes";
    const string BeaconShellPath = CacheFolder + "/Beacon shell.mat";
    const string BeaconStalkPath = CacheFolder + "/Beacon stalk.mat";
    const string CaseShellPath = CacheFolder + "/Case shell.mat";
    const string CaseTrimPath = CacheFolder + "/Case trim.mat";
    const string CaseScreenPath = CacheFolder + "/Case screen.mat";
    const float AnglerLength = 3.2f;
    // The Blender angler's body runs 0.97 units, from its lip to its tail tip; the collectibles are in metres.
    const float BlenderBodyLength = 0.97f;
    static readonly Vector3 RobotStart = new Vector3(0f, 7f, -168f);
    static readonly Color LureColour = new Color(0.45f, 1f, 0.85f);

    struct AnglerSpot
    {
        public string Name;
        public Vector3 Near;
        public Vector3 Face;
    }

    // Where the anglers lurk, each facing where the robot is likely to come from: one beside the central avenue on the
    // way in from the start, and one near each lure beacon (alley, fountain, roof) and data case (transit stop), so a
    // scan there shows two lights that look alike.
    static readonly AnglerSpot[] Anglers =
    {
        new AnglerSpot { Name = "central avenue", Near = new Vector3(7f, 4f, -62f), Face = new Vector3(0f, 4f, -120f) },
        new AnglerSpot { Name = "southeast alley", Near = new Vector3(54f, 4f, -30f), Face = new Vector3(54f, 3f, -54f) },
        new AnglerSpot { Name = "fountain plaza", Near = new Vector3(-8f, 4f, -10f), Face = new Vector3(0f, 4f, -40f) },
        new AnglerSpot { Name = "municipal offices roof", Near = new Vector3(-34f, 36f, 12f), Face = new Vector3(-48f, 34f, 30f) },
        new AnglerSpot { Name = "transit stop", Near = new Vector3(46f, 4f, 94f), Face = new Vector3(32f, 3f, 94f) },
    };

    // How the Blender models arrive, worked out from the angler (its jaw is at the front, its lure on top) and the same
    // for every model, since they are all exported alike: the turn that puts them facing +Z with Y up, and the scale from
    // imported units to Blender's.
    static Quaternion modelLay = Quaternion.identity;
    static float modelScale = 1f;

    // ---------- Angler fish ----------

    static GameObject BuildAnglerPrefab()
    {
        EnsureFolder(AnglerMeshFolder);
        GameObject model = LoadModel(AnglerModelPath);
        Transform body = Part(model, "Body"), jaw = Part(model, "Jaw"), lure = Part(model, "Lure"), bulb = Part(model, "Bulb");
        Bounds bounds = WorkOutModelLayout(body, jaw, bulb);
        // Imported units to fish units: the body one unit long, centred.
        float unit = modelScale / BlenderBodyLength;
        Vector3 centre = bounds.center;
        Vector3 At(Vector3 point) => modelLay * (point - centre) * unit;

        var materials = new Dictionary<string, Material>
        {
            ["Angler skin"] = Unseen(LitMaterial(AnglerSkinPath, new Color(0.1f, 0.11f, 0.13f), 0f, 0.35f)),
            ["Angler teeth"] = Unseen(LitMaterial(AnglerTeethPath, new Color(0.5f, 0.48f, 0.43f), 0f, 0.5f)),
            ["Angler eye"] = Unseen(LitMaterial(AnglerEyePath, new Color(0.01f, 0.01f, 0.012f), 0f, 0.92f)),
            ["Lure bulb"] = LureBulbMaterial(),
        };
        Mesh bodyMesh = Bake(body, centre, unit, AnglerMeshFolder + "/Angler body.asset");
        Mesh jawMesh = Bake(jaw, jaw.position, unit, AnglerMeshFolder + "/Angler jaw.asset");
        Mesh stalkMesh = Bake(lure, lure.position, unit, AnglerMeshFolder + "/Angler lure stalk.asset");
        Mesh bulbMesh = Bake(bulb, bulb.position, unit, AnglerMeshFolder + "/Angler lure bulb.asset");
        Debug.Log($"ANGLER_MESH: body {bodyMesh.bounds.size}, jaw hinge {At(jaw.position)}, lure {At(lure.position)}, bulb {At(bulb.position)}");
        if (At(jaw.position).z <= 0f || At(bulb.position).y <= 0f) throw new Exception("The angler came out back to front or upside down.");

        var root = new GameObject("Angler fish");
        try
        {
            var shape = new GameObject("Model").transform;
            shape.SetParent(root.transform, false);
            shape.localScale = Vector3.one * AnglerLength;
            GameObject bodyPart = MeshPart("Body", shape, Vector3.zero, bodyMesh, Materials(body, materials));
            GameObject jawPart = MeshPart("Jaw", shape, At(jaw.position), jawMesh, Materials(jaw, materials));
            GameObject stalk = MeshPart("Lure", shape, At(lure.position), stalkMesh, Materials(lure, materials));
            GameObject bulbPart = MeshPart("Bulb", stalk.transform, At(bulb.position) - At(lure.position), bulbMesh, Materials(bulb, materials));
            // The bulb hangs about 1.25 m from the head: a 1.1 m lamp leaves the fish unlit.
            LureGlow glow = AddLureLight(bulbPart, stalk.transform, 1.1f);

            var brain = root.AddComponent<RoamingFish>();
            var data = new SerializedObject(brain);
            data.FindProperty("lurk").boolValue = true;
            // In the dark city: the LIGHT beam landing on it gives the robot away, and once it hunts there is no
            // outswimming it, only hiding (out of its line of sight) or CHAFF.
            data.FindProperty("lockOnWhenHunting").boolValue = true;
            data.FindProperty("beamNoticeSeconds").floatValue = 0.9f;
            void Set(string name, float value) => data.FindProperty(name).floatValue = value;
            // An ambush predator: it barely sees beyond its lure, but sees all round, notices almost at once and strikes
            // faster than the robot can boost; it doesn't chase far from its post.
            Set("patrolSpeed", 2f);
            Set("investigateSpeed", 3f);
            Set("chaseSpeed", 13f);
            Set("lungeSpeed", 24f);
            Set("acceleration", 16f);
            Set("patrolTurnRate", 50f);
            Set("chaseTurnRate", 200f);
            Set("bodyLength", AnglerLength);
            Set("bodyRadius", 0.7f);
            Set("clearance", 1f);
            Set("huntingClearance", 0.6f);
            Set("separation", 6f);
            Set("sightRange", 10f);
            Set("lightSightRange", 18f);
            Set("fieldOfView", 360f);
            Set("closeRange", 10f);
            Set("hearingRange", 0f);
            Set("suspicion", 0.9f);
            Set("closeNoticeSeconds", 0.12f);
            Set("farNoticeSeconds", 0.3f);
            Set("forgetPerSecond", 0.5f);
            Set("loseSightSeconds", 1.5f);
            Set("investigateSeconds", 2f);
            Set("searchSeconds", 3f);
            Set("leashDistance", 25f);
            Set("lungeRange", 9f);
            Set("lungeSeconds", 0.6f);
            Set("biteRadius", 2f);
            Set("biteEnergy", 40f);
            Set("knockback", 13f);
            Set("recoverSeconds", 1.2f);
            Set("biteCooldown", 1.5f);
            data.ApplyModifiedPropertiesWithoutUndo();

            var motion = root.AddComponent<FishSwimMotion>();
            var swim = new SerializedObject(motion);
            swim.FindProperty("body").objectReferenceValue = bodyPart.GetComponent<MeshFilter>();
            swim.FindProperty("beatsPerSecond").floatValue = 0.5f;
            swim.FindProperty("fullSpeedBeats").floatValue = 3.5f;
            swim.FindProperty("swing").floatValue = 0.06f;
            swim.FindProperty("headSway").floatValue = 0.06f;
            swim.ApplyModifiedPropertiesWithoutUndo();

            var look = new SerializedObject(root.AddComponent<AnglerLook>());
            look.FindProperty("jaw").objectReferenceValue = jawPart.transform;
            look.FindProperty("lure").objectReferenceValue = glow;
            look.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, AnglerPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// No reflections of the murk, which would outline the fish from afar: only a real light (the robot's, or the lure's
    /// up close) shows the surface, so from a distance an angler is nothing but its lure.
    /// </summary>
    static Material Unseen(Material material)
    {
        material.SetFloat("_EnvironmentReflections", 0f);
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        material.SetFloat("_SpecularHighlights", 1f);
        material.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>Works out modelLay and modelScale from the angler's body, jaw and bulb; returns the body's bounds.</summary>
    static Bounds WorkOutModelLayout(Transform body, Transform jaw, Transform bulb)
    {
        Bounds bounds = WorldBounds(body);
        Vector3 size = bounds.size;
        Vector3 axis = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
        float length = Vector3.Dot(size, axis);
        Vector3 forward = axis * Mathf.Sign(Vector3.Dot(jaw.position - bounds.center, axis));
        Vector3 up = Snap(Vector3.ProjectOnPlane(bulb.position - bounds.center, forward));
        modelLay = Quaternion.Inverse(Quaternion.LookRotation(forward, up));
        modelScale = BlenderBodyLength / length;
        Debug.Log($"MODEL_LAYOUT: angler body {length:0.###} long, head toward {forward}, lure toward {up}; "
            + $"turned {modelLay.eulerAngles}, scaled {modelScale:0.###}");
        return bounds;
    }

    static Vector3 Snap(Vector3 v)
    {
        Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        return a.x >= a.y && a.x >= a.z ? Vector3.right * Mathf.Sign(v.x) : a.y >= a.z ? Vector3.up * Mathf.Sign(v.y) : Vector3.forward * Mathf.Sign(v.z);
    }

    /// <summary>
    /// Puts the shared lure light on a bulb: glow, halo, lamp and the scanner's signal. The same on every lure, but for
    /// the lamp's reach: a beacon's lights the ground round it, an angler's only the tip of its stalk, so the fish behind
    /// the light stays black.
    /// </summary>
    static LureGlow AddLureLight(GameObject bulb, Transform stalk, float lampRange)
    {
        var bulbRenderer = bulb.GetComponent<MeshRenderer>();
        bulbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var halo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        halo.name = "Halo";
        UnityEngine.Object.DestroyImmediate(halo.GetComponent<Collider>());
        halo.transform.SetParent(bulb.transform, false);
        var haloRenderer = halo.GetComponent<MeshRenderer>();
        haloRenderer.sharedMaterial = LureHaloMaterial();
        haloRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        haloRenderer.receiveShadows = false;
        haloRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        haloRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

        var lamp = new GameObject("Glow").AddComponent<Light>();
        lamp.transform.SetParent(bulb.transform, false);
        lamp.type = LightType.Point;
        lamp.color = LureColour;
        lamp.range = lampRange;
        lamp.intensity = 1.2f;
        lamp.shadows = LightShadows.None;

        var glow = bulb.AddComponent<LureGlow>();
        var data = new SerializedObject(glow);
        data.FindProperty("bulb").objectReferenceValue = bulbRenderer;
        data.FindProperty("halo").objectReferenceValue = haloRenderer;
        data.FindProperty("lamp").objectReferenceValue = lamp;
        data.FindProperty("swayPivot").objectReferenceValue = stalk;
        data.FindProperty("colour").colorValue = LureColour;
        data.ApplyModifiedPropertiesWithoutUndo();
        bulb.AddComponent<ScanTarget>();
        return glow;
    }

    static Material LureBulbMaterial()
    {
        Material bulb = LitMaterial(LureBulbPath, new Color(0.2f, 0.45f, 0.4f), 0f, 0.6f);
        Glow(bulb, LureColour * 3f);
        return bulb;
    }

    static Material LureHaloMaterial()
    {
        var halo = AssetDatabase.LoadAssetAtPath<Material>(LureHaloPath);
        if (halo == null)
        {
            Shader shader = Shader.Find("Low Signal/Lure Halo");
            if (shader == null) throw new Exception("The Low Signal/Lure Halo shader is missing.");
            halo = new Material(shader);
            AssetDatabase.CreateAsset(halo, LureHaloPath);
        }
        halo.SetColor("_Color", LureColour * 0.9f);
        halo.SetFloat("_Size", 1.6f);
        halo.SetFloat("_FadeStart", 40f);
        halo.SetFloat("_FadeEnd", 100f);
        EditorUtility.SetDirty(halo);
        return halo;
    }

    // ---------- Blueprint collectibles ----------

    /// <summary>A collectible made to look like an angler's lure: a light held up on a stalk over a small anchored beacon.</summary>
    static GameObject BuildBeaconPrefab()
    {
        EnsureFolder(CacheMeshFolder);
        GameObject model = LoadModel(BeaconModelPath);
        Transform beacon = Part(model, "Beacon"), stalk = Part(model, "Stalk"), bulb = Part(model, "Bulb");
        Vector3 origin = beacon.position;
        Vector3 At(Vector3 point) => modelLay * (point - origin) * modelScale;
        var materials = new Dictionary<string, Material>
        {
            ["Beacon shell"] = LitMaterial(BeaconShellPath, new Color(0.12f, 0.13f, 0.14f), 0.6f, 0.4f),
            ["Beacon stalk"] = LitMaterial(BeaconStalkPath, new Color(0.05f, 0.05f, 0.06f), 0.2f, 0.3f),
            ["Lure bulb"] = LureBulbMaterial(),
        };
        Mesh baseMesh = Bake(beacon, origin, modelScale, CacheMeshFolder + "/Lure beacon base.asset");
        Mesh stalkMesh = Bake(stalk, stalk.position, modelScale, CacheMeshFolder + "/Lure beacon stalk.asset");
        Mesh bulbMesh = Bake(bulb, bulb.position, modelScale, CacheMeshFolder + "/Lure beacon bulb.asset");
        Debug.Log($"BEACON_MESH: base {baseMesh.bounds.size}, stalk at {At(stalk.position)}, bulb at {At(bulb.position)}");

        var root = new GameObject("Lure beacon");
        try
        {
            MeshPart("Beacon", root.transform, Vector3.zero, baseMesh, Materials(beacon, materials));
            GameObject stalkPart = MeshPart("Stalk", root.transform, At(stalk.position), stalkMesh, Materials(stalk, materials));
            GameObject bulbPart = MeshPart("Bulb", stalkPart.transform, At(bulb.position) - At(stalk.position), bulbMesh, Materials(bulb, materials));
            LureGlow glow = AddLureLight(bulbPart, stalkPart.transform, 3f);
            stalkPart.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var solid = root.AddComponent<BoxCollider>();
            solid.center = baseMesh.bounds.center;
            solid.size = baseMesh.bounds.size;

            var cache = root.AddComponent<BlueprintCache>();
            var data = new SerializedObject(cache);
            data.FindProperty("signal").objectReferenceValue = bulbPart.GetComponent<ScanTarget>();
            data.FindProperty("lure").objectReferenceValue = glow;
            data.FindProperty("glowParts").arraySize = 0;
            data.FindProperty("reachPoint").vector3Value = new Vector3(0f, 0.3f, 0f);
            data.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, BeaconPrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    /// <summary>A collectible that looks different: a rugged orange data case with a glowing screen.</summary>
    static GameObject BuildCasePrefab()
    {
        EnsureFolder(CacheMeshFolder);
        GameObject model = LoadModel(CaseModelPath);
        Transform part = Part(model, "Data case");
        Material screen = LitMaterial(CaseScreenPath, new Color(0.02f, 0.07f, 0.09f), 0f, 0.85f);
        Glow(screen, new Color(0.15f, 0.88f, 1f));
        var materials = new Dictionary<string, Material>
        {
            ["Case shell"] = LitMaterial(CaseShellPath, new Color(0.55f, 0.3f, 0.07f), 0f, 0.35f),
            ["Case trim"] = LitMaterial(CaseTrimPath, new Color(0.06f, 0.06f, 0.07f), 0.4f, 0.3f),
            ["Case screen"] = screen,
        };
        Mesh mesh = Bake(part, part.position, modelScale, CacheMeshFolder + "/Data case.asset");
        Debug.Log($"CASE_MESH: {mesh.bounds.size} centred at {mesh.bounds.center}");

        var root = new GameObject("Data case");
        try
        {
            GameObject casePart = MeshPart("Data case", root.transform, Vector3.zero, mesh, Materials(part, materials));
            var solid = root.AddComponent<BoxCollider>();
            solid.center = mesh.bounds.center;
            solid.size = mesh.bounds.size;
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(0f, 0.2f, mesh.bounds.max.z + 0.35f);
            lamp.type = LightType.Point;
            lamp.color = new Color(0.15f, 0.88f, 1f);
            lamp.range = 3.5f;
            lamp.intensity = 1.2f;
            lamp.shadows = LightShadows.None;
            var signal = root.AddComponent<ScanTarget>();
            var marker = new SerializedObject(signal);
            marker.FindProperty("markerOffset").vector3Value = new Vector3(0f, 0.7f, 0f);
            marker.ApplyModifiedPropertiesWithoutUndo();

            var cache = root.AddComponent<BlueprintCache>();
            var data = new SerializedObject(cache);
            data.FindProperty("signal").objectReferenceValue = signal;
            SerializedProperty glowing = data.FindProperty("glowParts");
            glowing.arraySize = 1;
            glowing.GetArrayElementAtIndex(0).objectReferenceValue = casePart.GetComponent<Renderer>();
            data.FindProperty("lamp").objectReferenceValue = lamp;
            data.FindProperty("reachPoint").vector3Value = new Vector3(0f, 0.25f, 0f);
            data.ApplyModifiedPropertiesWithoutUndo();
            return PrefabUtility.SaveAsPrefabAsset(root, CasePrefabPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    // ---------- Placing anglers ----------

    static void PlaceAnglers(Transform root, GameObject anglerPrefab)
    {
        Transform group = Node("Angler fish", root, Vector3.zero);
        foreach (AnglerSpot spot in Anglers)
        {
            Vector3 post = FindAnglerSpot(spot, out Vector3 facing);
            var angler = (GameObject)PrefabUtility.InstantiatePrefab(anglerPrefab, group);
            angler.name = "Angler - " + spot.Name;
            angler.transform.SetPositionAndRotation(post, Quaternion.LookRotation(facing));
            Debug.Log($"ANGLER: {angler.name} at {post}, facing {facing}");
        }
    }

    /// <summary>Open water near the spot, with sky above (not inside a building), room for the fish and its lure.</summary>
    static Vector3 FindAnglerSpot(AnglerSpot spot, out Vector3 facing)
    {
        const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
        int nearStart = 0, crowded = 0, covered = 0, noGround = 0, boxedIn = 0;
        string roof = "";
        for (int i = 0; i < 500; i++)
        {
            float angle = i * 2.4f, radius = Mathf.Sqrt(i) * 0.9f;
            foreach (float rise in new[] { 0f, 2f, -1.5f, 4f })
            {
                Vector3 point = spot.Near + new Vector3(Mathf.Cos(angle) * radius, rise, Mathf.Sin(angle) * radius);
                if (Vector3.Distance(point, RobotStart) < 60f) { nearStart++; continue; }
                if (Physics.CheckSphere(point, 2.2f, ~0, Ignore)) { crowded++; continue; }
                // Up to just under the city's invisible "Upper swim limit" at 150 m: anything hit before it is a roof.
                if (Physics.Raycast(point, Vector3.up, out RaycastHit above, 140f - point.y, ~0, Ignore))
                {
                    covered++;
                    if (roof.Length == 0) roof = $" (first roof: {above.collider.name} at {above.point})";
                    continue;
                }
                if (!Physics.Raycast(point, Vector3.down, out RaycastHit ground, 40f, ~0, Ignore) || ground.distance < 2.5f) { noGround++; continue; }
                facing = Facing(point, spot.Face);
                if (facing == Vector3.zero) { boxedIn++; continue; }
                return point;
            }
        }
        throw new Exception($"No open water for an angler near {spot.Near}: {nearStart} near the start, {crowded} crowded, "
            + $"{covered} under cover{roof}, {noGround} without ground below, {boxedIn} boxed in");
    }

    /// <summary>Toward the given point if there is open water that way (and room behind for the tail), else the most open way.</summary>
    static Vector3 Facing(Vector3 point, Vector3 toward)
    {
        const QueryTriggerInteraction Ignore = QueryTriggerInteraction.Ignore;
        float Open(Vector3 direction) => Physics.SphereCast(point, 0.9f, direction, out RaycastHit hit, 30f, ~0, Ignore) ? hit.distance : 30f;
        bool Room(Vector3 direction) => !Physics.CheckSphere(point - direction * 1.6f, 1f, ~0, Ignore)
            && !Physics.CheckSphere(point + direction * 2.2f + Vector3.up, 0.6f, ~0, Ignore);
        Vector3 want = Vector3.ProjectOnPlane(toward - point, Vector3.up).normalized;
        if (want != Vector3.zero && Open(want) >= 10f && Room(want)) return want;
        Vector3 best = Vector3.zero;
        float bestScore = float.NegativeInfinity;
        for (int k = 0; k < 16; k++)
        {
            Vector3 direction = Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward;
            float open = Open(direction);
            if (open < 10f || !Room(direction)) continue;
            float score = open + 10f * Vector3.Dot(direction, want);
            if (score > bestScore) { best = direction; bestScore = score; }
        }
        return best;
    }

    // ---------- Model helpers ----------

    static GameObject LoadModel(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) throw new Exception(path + " is missing: run Characters/Angler/Blender~/angler_and_lures.py in Blender first.");
        if (!importer.isReadable || importer.importAnimation || importer.importCameras || importer.importLights)
        {
            importer.isReadable = true;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    static Transform Part(GameObject model, string name)
    {
        Transform found = model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        if (found == null) throw new Exception(model.name + " has no part called " + name);
        return found;
    }

    static Bounds WorldBounds(Transform part)
    {
        Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = mesh.vertices;
        var bounds = new Bounds(part.TransformPoint(vertices[0]), Vector3.zero);
        foreach (Vector3 vertex in vertices) bounds.Encapsulate(part.TransformPoint(vertex));
        return bounds;
    }

    /// <summary>
    /// A copy of a model part's mesh as an asset: placed relative to the pivot (a point in the imported model), turned
    /// the right way round by modelLay and scaled.
    /// </summary>
    static Mesh Bake(Transform part, Vector3 pivot, float scale, string path)
    {
        Mesh source = part.GetComponent<MeshFilter>().sharedMesh;
        Matrix4x4 toModel = part.localToWorldMatrix;
        Vector3[] vertices = source.vertices, normals = source.normals;
        for (int i = 0; i < vertices.Length; i++)
        {
            vertices[i] = modelLay * (toModel.MultiplyPoint3x4(vertices[i]) - pivot) * scale;
            if (i < normals.Length) normals[i] = (modelLay * toModel.MultiplyVector(normals[i])).normalized;
        }
        var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path) };
        mesh.vertices = vertices;
        if (normals.Length == vertices.Length) mesh.normals = normals;
        if (source.uv.Length == vertices.Length) mesh.uv = source.uv;
        mesh.subMeshCount = source.subMeshCount;
        // A mirroring transform turns the faces inside out; wind them the other way to keep them facing out.
        bool mirrored = toModel.determinant < 0f;
        for (int s = 0; s < source.subMeshCount; s++)
        {
            int[] triangles = source.GetTriangles(s);
            if (mirrored)
                for (int t = 0; t < triangles.Length; t += 3)
                    (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
            mesh.SetTriangles(triangles, s);
        }
        if (normals.Length != vertices.Length) mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return SaveMesh(mesh, path);
    }

    static Mesh SaveMesh(Mesh mesh, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        // Keep the asset (and its GUID) and replace its contents.
        EditorUtility.CopySerialized(mesh, existing);
        UnityEngine.Object.DestroyImmediate(mesh);
        EditorUtility.SetDirty(existing);
        return existing;
    }

    /// <summary>The part's materials in submesh order, matched to ours by the names they were given in Blender.</summary>
    static Material[] Materials(Transform part, Dictionary<string, Material> byName)
    {
        return part.GetComponent<Renderer>().sharedMaterials.Select(imported =>
        {
            string name = imported != null ? imported.name : "";
            foreach (KeyValuePair<string, Material> pair in byName)
                if (name == pair.Key || name.StartsWith(pair.Key)) return pair.Value;
            throw new Exception(part.name + " has a material Low Signal doesn't know: '" + name + "'");
        }).ToArray();
    }

    static GameObject MeshPart(string name, Transform parent, Vector3 position, Mesh mesh, Material[] materials)
    {
        var part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterials = materials;
        return part;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
