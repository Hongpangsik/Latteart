using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Editor-only utility for generating a standalone PC fluid prototype scene.
/// Does not modify LattePlay, LattePlay_VR, or legacy renderer scripts.
/// </summary>
public static class LatteFluidTestSceneCreator
{
    [MenuItem("Latte Art/Fluid/Create Isolated Test Scene")]
    private static void CreateTestScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        Scene scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject cameraObject = new GameObject("Fluid Test Camera");
        Camera camera = cameraObject.AddComponent<Camera>();
        cameraObject.AddComponent<AudioListener>();
        camera.orthographic = true;
        camera.orthographicSize = 5f;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.09f, 0.08f, 0.09f, 1f);
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);
        cameraObject.tag = "MainCamera";

        GameObject canvasObject = new GameObject(
            "Fluid Test Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(900f, 900f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject imageObject = new GameObject(
            "Fluid Surface Preview", typeof(RectTransform), typeof(RawImage));
        imageObject.transform.SetParent(canvasObject.transform, false);
        RectTransform rect = imageObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(700f, 700f);
        RawImage image = imageObject.GetComponent<RawImage>();
        image.color = Color.white;

        GameObject simulatorObject = new GameObject("LatteFluidSimulator (Independent)");
        simulatorObject.AddComponent<LatteFluidSimulator>();
        LatteFluidMouseInput mouseInput =
            simulatorObject.AddComponent<LatteFluidMouseInput>();
        SerializedObject mouseSettings = new SerializedObject(mouseInput);
        mouseSettings.FindProperty("previewImage").objectReferenceValue = image;
        mouseSettings.FindProperty("inputCamera").objectReferenceValue = camera;
        mouseSettings.ApplyModifiedPropertiesWithoutUndo();

        const string path = "Assets/Scenes/LattePlay_FluidTest.unity";
        if (!EditorSceneManager.SaveScene(scene, path))
        {
            Debug.LogError("[Fluid Test] Could not save scene: " + path);
            return;
        }
        AssetDatabase.Refresh();
        Selection.activeGameObject = simulatorObject;
        Debug.Log("[Fluid Test] Created: " + path +
            " | Play > hold left mouse to inject > C reset > P PNG.");
    }
}
