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
    [SerializeField] private LatteArtPainter legacyPainter;
    [SerializeField] private LatteFoamSimulator foamSimulator;
    [SerializeField] private bool useFoam;
    [SerializeField] private LatteResultUI resultUI;
    [SerializeField] private RawImage targetPreview;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private GameObject playPanel;
    [SerializeField] private Behaviour[] pauseOnSubmit;
    [SerializeField] private string titleScene = "MainTitle";
    private Texture2D submitted;
    private bool busy;
    private void Start()
    {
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
            float? score = stage == Stage.Practice ? (float?)null : LatteImageEvaluator.Compare(referenceImage,snapshot);
            submitted = snapshot; snapshot = null;
            if(pauseOnSubmit != null) foreach(var behaviour in pauseOnSubmit) if(behaviour != null && behaviour != this) behaviour.enabled = false;
            if(playPanel != null) playPanel.SetActive(false);
            resultUI.Show(stage == Stage.Practice ? null : referenceImage,submitted,score,path);
            Debug.Log("Saved: "+path+" Score: "+score);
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