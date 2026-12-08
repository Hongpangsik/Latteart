using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using System.IO;
public class LatteStageController : MonoBehaviour
{
    public enum Stage { Practice, Heart, Rosetta }
    [SerializeField] private Stage stage;
    [SerializeField] private Texture2D referenceImage;
    [SerializeField] private Texture2D practiceHeartReference, practiceRosettaReference;
    [SerializeField, Range(0,100)] private float recognitionThreshold=65f;
    [SerializeField] private LatteArtPainter legacyPainter;
    [SerializeField] private LatteFoamSimulator foamSimulator;
    [SerializeField] private bool useFoam;
    [SerializeField] private LatteResultUI resultUI;
    [SerializeField] private RawImage targetPreview;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private GameObject playPanel;
    [SerializeField] private Behaviour[] pauseOnSubmit;
    [SerializeField] private string titleScene = "MainTitle";
    [Header("Pitcher Input Mode")]
    [SerializeField] private MousePitcherController mouseInput;
    [SerializeField] private LatteHandPitcherBridge handInput;
    [SerializeField] private MilkPourController milkInput;
    [SerializeField] private bool startWithHandTracking;
    [SerializeField] private GameObject mouseCamera;
    [SerializeField] private GameObject xrOrigin;
    [Header("VR Canvas")]
    [SerializeField] private Canvas stageCanvas;
    [SerializeField] private Camera xrUICamera;
    [SerializeField, Min(0.3f)] private float vrUIDistance = 1.5f;
    [SerializeField, Min(0.2f)] private float vrUIWidth = 1.4f;
    [SerializeField] private float vrUIVerticalOffset = 0.15f;
    private Transform canvasParent;
    private Vector3 canvasPosition, canvasScale;
    private Quaternion canvasRotation;
    private Vector2 canvasSize, canvasAnchorMin, canvasAnchorMax, canvasPivot;
    private Vector3 canvasAnchoredPosition;
    private RenderMode canvasRenderMode;
    private Camera canvasCamera;
    private bool canvasCached;
    private void SwitchCanvas(bool hand)
    {
        if (stageCanvas == null) return;
        RectTransform rect = (RectTransform)stageCanvas.transform;
        if (!canvasCached)
        {
            canvasParent = rect.parent;
            canvasPosition = rect.localPosition;
            canvasRotation = rect.localRotation;
            canvasScale = rect.localScale;
            canvasSize = rect.rect.size;
            canvasAnchorMin = rect.anchorMin;
            canvasAnchorMax = rect.anchorMax;
            canvasPivot = rect.pivot;
            canvasAnchoredPosition = rect.anchoredPosition3D;
            canvasRenderMode = stageCanvas.renderMode;
            canvasCamera = stageCanvas.worldCamera;
            canvasCached = true;
        }
        if (hand)
        {
            Camera cam = xrUICamera != null ? xrUICamera : (xrOrigin != null ? xrOrigin.GetComponentInChildren<Camera>(true) : null);
            if (cam == null) { Debug.LogWarning("Assign XR UI Camera."); return; }
            stageCanvas.renderMode = RenderMode.WorldSpace;
            stageCanvas.worldCamera = cam;
            rect.SetParent(cam.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = canvasSize.x > 0 && canvasSize.y > 0 ? canvasSize : new Vector2(1920,1080);
            rect.localPosition = new Vector3(0f, vrUIVerticalOffset, vrUIDistance);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one * (vrUIWidth / rect.sizeDelta.x);
        }
        else
        {
            rect.SetParent(canvasParent, false);
            stageCanvas.renderMode = canvasRenderMode;
            stageCanvas.worldCamera = canvasCamera;
            rect.anchorMin = canvasAnchorMin;
            rect.anchorMax = canvasAnchorMax;
            rect.pivot = canvasPivot;
            rect.sizeDelta = canvasSize;
            rect.localRotation = canvasRotation;
            rect.localScale = canvasScale;
            rect.localPosition = canvasPosition;
            rect.anchoredPosition3D = canvasAnchoredPosition;
        }
    }
    [Header("VR Cup Placement")]
    [SerializeField] private Transform latteCup;
    [SerializeField] private float vrCupY = 0.88461f;
    [SerializeField] private float vrCupZ = -2.5321f;
    private Vector3 originalCupPosition;
    private bool cupPositionCached;
    private void SwitchCupPosition(bool hand)
    {
        if (latteCup == null)
        {
            var cup = GameObject.Find("LatteCup");
            if (cup != null) latteCup = cup.transform;
        }
        if (latteCup == null) return;
        if (!cupPositionCached)
        {
            originalCupPosition = latteCup.position;
            cupPositionCached = true;
        }
        latteCup.position = hand ? new Vector3(originalCupPosition.x, vrCupY, vrCupZ) : originalCupPosition;
    }
    private bool handMode;
    public void UseMouse() => SetInputMode(false);
    public void UseHandTracking() => SetInputMode(true);
    public void SetHandTracking(bool enabled) => SetInputMode(enabled);
    private void SetInputMode(bool hand)
    {
        if (busy) return;
        if (mouseInput == null || handInput == null || milkInput == null) {
            Debug.LogWarning("Assign mouse, hand and milk input references before switching.");
            return;
        }
        mouseInput.enabled = false;
        handInput.enabled = false;
        milkInput.SetRequirePinchToPour(hand);
        handMode = hand;
        SwitchCupPosition(hand);
        if (mouseCamera != null && xrOrigin != null)
        {
            if (hand) { mouseCamera.SetActive(false); xrOrigin.SetActive(true); }
            else { xrOrigin.SetActive(false); mouseCamera.SetActive(true); }
        }
        SwitchCanvas(hand);
        if (hand) handInput.enabled = true;
        else mouseInput.enabled = true;
    }
    [Header("Practice Drawing Modes")]
    [SerializeField] private LatteFoamPitcherInput foamInput;
    [SerializeField] private LatteHeartController legacyHeartController;
    public void UseHeartDrawing() => SetDrawingMode(0);
    public void UseRosettaDrawing() => SetDrawingMode(1);
    public void UseFluidDrawing() => SetDrawingMode(2);
    private void SetDrawingMode(int mode)
    {
        if (busy || stage != Stage.Practice) return;
        if (legacyPainter == null || foamSimulator == null || foamInput == null ||
            legacyPainter.DrawingTexture == null || foamSimulator.OutputTexture == null)
        {
            Debug.LogWarning("Assign and initialize both practice drawing systems.");
            return;
        }
        foamInput.enabled = false;
        foamSimulator.enabled = false;
        legacyPainter.enabled = false;
        if (legacyHeartController != null) legacyHeartController.enabled = false;
        useFoam = mode == 2;
        legacyPainter.SetPatternMode(mode == 1 ? LatteArtPainter.PatternMode.Rosetta : LatteArtPainter.PatternMode.Heart);
        foamSimulator.ResetFluid();
        foamSimulator.BindSurfaceTexture(useFoam ? (Texture)foamSimulator.OutputTexture : legacyPainter.DrawingTexture);
        if (useFoam) { foamSimulator.enabled = true; foamInput.enabled = true; }
        else {
            legacyPainter.enabled = true;
            if (legacyHeartController != null) legacyHeartController.enabled = mode == 0;
        }
    }
    private Texture2D submitted;
    private bool busy;
    private void Start()
    {
        if(mouseInput != null && handInput != null && milkInput != null)
            SetInputMode(startWithHandTracking || Application.platform == RuntimePlatform.Android || UnityEngine.XR.XRSettings.isDeviceActive);
        if(stage == Stage.Practice && foamSimulator != null && foamInput != null) UseHeartDrawing();
        if(resultUI != null) resultUI.Hide();
        if(targetPreview != null) { targetPreview.texture = referenceImage; targetPreview.gameObject.SetActive(stage != Stage.Practice && referenceImage != null); }
    }
    public void Submit()
    {
        if(busy) return;
        busy = true;
        Texture2D snapshot = null;
        try {
            if(stage != Stage.Practice && referenceImage == null) throw new System.InvalidOperationException("Assign the stage reference image.");
            if(resultUI == null) throw new System.InvalidOperationException("Assign Result UI.");
            Texture source = useFoam ? (foamSimulator != null ? foamSimulator.OutputTexture : null) : (legacyPainter != null ? legacyPainter.DrawingTexture : null);
            snapshot = LatteImageEvaluator.Capture(source);
            string folder = Path.Combine(Application.persistentDataPath,"LatteArt",stage.ToString());
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder,System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"_"+System.Guid.NewGuid().ToString("N")+".png");
            File.WriteAllBytes(path,snapshot.EncodeToPNG());
            LatteImageEvaluator.Result score = stage == Stage.Practice ? null : LatteImageEvaluator.Evaluate(referenceImage,snapshot,stage==Stage.Rosetta);
            string pattern="자유 패턴";
            if(stage==Stage.Practice) {
                float h=practiceHeartReference!=null?LatteImageEvaluator.Evaluate(practiceHeartReference,snapshot,false).scores[0]:0;
                float r=practiceRosettaReference!=null?LatteImageEvaluator.Evaluate(practiceRosettaReference,snapshot,true).scores[0]:0;
                if(Mathf.Max(h,r)>=recognitionThreshold) pattern=h>=r?"하트 패턴":"로제타 패턴";
            }
            submitted = snapshot; snapshot = null;
            if(stage == Stage.Practice && foamInput != null) foamInput.enabled = false;
            if(stage == Stage.Practice && foamSimulator != null) foamSimulator.enabled = false;
            if(mouseInput != null) mouseInput.enabled = false;
            if(handInput != null) handInput.enabled = false;
            if(pauseOnSubmit != null) foreach(var behaviour in pauseOnSubmit) if(behaviour != null && behaviour != this) behaviour.enabled = false;
            if(playPanel != null) playPanel.SetActive(false);
            resultUI.Show(stage == Stage.Practice ? null : referenceImage,submitted,score,path,pattern);
            Debug.Log("Saved: "+path+" Score: "+(score!=null?score.totalScore.ToString("F1"):pattern));
        } catch(System.Exception e) {
            busy = false;
            if(statusText != null) statusText.text = e.Message;
            Debug.LogException(e);
        } finally { if(snapshot != null) Destroy(snapshot); }
    }
    public void Retry() => SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    public void ResetStage() => Retry();
    public void ReturnToTitle()
    {
        if(Application.CanStreamedLevelBeLoaded(titleScene)) SceneManager.LoadScene(titleScene);
        else Debug.LogError("Scene not registered: "+titleScene);
    }
    private void OnDestroy() { if(submitted != null) Destroy(submitted); }
}