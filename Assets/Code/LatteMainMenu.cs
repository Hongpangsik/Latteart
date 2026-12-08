using UnityEngine;
using UnityEngine.SceneManagement;
public class LatteMainMenu : MonoBehaviour
{
    [SerializeField] private string practiceScene = "LattePlay_Practice";
    [SerializeField] private string heartScene = "LattePlay_Heart";
    [SerializeField] private string rosettaScene = "LattePlay_Rosetta";
    [Header("VR Menu")]
    [SerializeField] private Canvas menuCanvas;
    [SerializeField] private GameObject xrOrigin;
    [SerializeField] private Camera xrCamera;
    [SerializeField] private GameObject mouseCamera;
    [SerializeField] private bool forceVR;
    [SerializeField] private float vrDistance = 1.5f;
    [SerializeField] private float vrWidth = 1.8f;
    private void Start()
    {
        bool vr = forceVR || Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive;
        if (!vr) { if (xrOrigin != null) xrOrigin.SetActive(false); return; }
        if (menuCanvas == null || xrOrigin == null || xrCamera == null)
        { Debug.LogWarning("Assign VR menu Canvas, XR Origin and XR Camera."); return; }
        RectTransform rect = (RectTransform)menuCanvas.transform;
        Canvas.ForceUpdateCanvases();
        Vector2 size = rect.rect.size;
        if (size.x <= 0 || size.y <= 0) size = new Vector2(1920,1080);
        xrOrigin.SetActive(true);
        if (mouseCamera != null && mouseCamera != xrCamera.gameObject) mouseCamera.SetActive(false);
        menuCanvas.renderMode = RenderMode.WorldSpace;
        menuCanvas.worldCamera = xrCamera;
        rect.SetParent(xrCamera.transform,false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f,.5f);
        rect.sizeDelta = size;
        rect.localPosition = new Vector3(0,0,vrDistance);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * (vrWidth / size.x);
    }
    public void StartPractice() => Load(practiceScene);
    public void StartHeart() => Load(heartScene);
    public void StartRosetta() => Load(rosettaScene);
    public void QuitGame() => Application.Quit();
    private void Load(string scene)
    {
        if (Application.CanStreamedLevelBeLoaded(scene)) SceneManager.LoadScene(scene);
        else Debug.LogError("Scene not registered: " + scene);
    }
}