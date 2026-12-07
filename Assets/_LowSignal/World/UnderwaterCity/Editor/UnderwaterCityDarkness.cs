using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// The city is pitch black: no light from the surface, no ambient light and no reflections, with black fog and a black
// background. All that shows is what gives off its own light: the robot (RobotGlow, and its LIGHT ability), fish eyes,
// lures, blueprint caches, and the scanner and sonar.
public static partial class UnderwaterCityBuilder
{
    const string SurfaceLightName = "Filtered light from surface";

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
            camera.backgroundColor = Color.black;
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera);
        }
        var player = UnityEngine.Object.FindFirstObjectByType<UnderwaterSwimController>();
        if (player == null) throw new Exception("The UnderwaterCity has no player.");
        if (player.GetComponent<RobotGlow>() == null) Undo.AddComponent<RobotGlow>(player.gameObject);
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log("CITY_DARKNESS: pitch black (no surface light, ambient or reflections; black fog and background); the robot gives off its own light.");
    }

    static void DarkRenderSettings()
    {
        RenderSettings.skybox = null;
        RenderSettings.sun = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        RenderSettings.ambientEquatorColor = Color.black;
        RenderSettings.ambientGroundColor = Color.black;
        RenderSettings.ambientIntensity = 0f;
        RenderSettings.reflectionIntensity = 0f;
        // Black fog still matters: it fades whatever the robot's lights reach into the dark with distance.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = Color.black;
        RenderSettings.fogDensity = .028f;
        DynamicGI.UpdateEnvironment();
    }
}
