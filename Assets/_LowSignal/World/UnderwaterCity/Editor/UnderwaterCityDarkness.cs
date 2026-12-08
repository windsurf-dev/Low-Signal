using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// The city is near black: no light from the surface and no reflections, just a faint deep-blue ambient so the outlines
// of the buildings read, fading into very dark teal fog and background. Everything else comes from what gives off its
// own light: the robot (RobotGlow, and its LIGHT ability), fish eyes, lures, blueprint caches, and the scanner.
public static partial class UnderwaterCityBuilder
{
    const string SurfaceLightName = "Filtered light from surface";
    static readonly Color CityAmbient = new Color(0.022f, 0.038f, 0.05f);
    static readonly Color CityFog = new Color(0.006f, 0.015f, 0.02f);

    [MenuItem("Low Signal/City/Make the city pitch black")]
    public static void MakePitchBlack()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (SceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
        PitchBlack();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
    }

    public static void MakePitchBlackBatch()
    {
        try
        {
            EditorSceneManager.OpenScene(ScenePath);
            PitchBlack();
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath);
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    static void PitchBlack()
    {
        DarkRenderSettings();
        GameObject surfaceLight = GameObject.Find(SurfaceLightName);
        if (surfaceLight != null)
        {
            Undo.RecordObject(surfaceLight, "Make the city pitch black");
            surfaceLight.SetActive(false);
        }
        foreach (Camera camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            Undo.RecordObject(camera, "Make the city pitch black");
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = CityFog;
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
        }
        var player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        if (player == null) throw new Exception("The UnderwaterCity has no player.");
        if (player.GetComponent<RobotGlow>() == null) Undo.AddComponent<RobotGlow>(player.gameObject);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("CITY_DARKNESS: near black (no surface light or reflections; faint blue ambient, dark teal fog and background); the robot gives off its own light.");
    }

    static void DarkRenderSettings()
    {
        RenderSettings.skybox = null;
        RenderSettings.sun = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = CityAmbient;
        RenderSettings.ambientEquatorColor = Color.black;
        RenderSettings.ambientGroundColor = Color.black;
        RenderSettings.ambientIntensity = 1f;
        RenderSettings.reflectionIntensity = 0f;
        // The fog fades the city into the dark with distance, so only nearby buildings show as silhouettes.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = CityFog;
        RenderSettings.fogDensity = .02f;
        DynamicGI.UpdateEnvironment();
    }
}
