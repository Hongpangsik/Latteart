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
        if (mouseCamera != null && xrOrigin != null)
        {
            if (hand) { mouseCamera.SetActive(false); xrOrigin.SetActive(true); }
            else { xrOrigin.SetActive(false); mouseCamera.SetActive(true); }
        }
        if (hand) handInput.enabled = true;
        else mouseInput.enabled = true;
    }
    private Texture2D submitted;
    private bool busy;
    private void Start()
    {
        if(mouseInput != null && handInput != null && milkInput != null)
            SetInputMode(startWithHandTracking);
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