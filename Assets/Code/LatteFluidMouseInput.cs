using UnityEngine;
using UnityEngine.UI;
using System.IO;

/// <summary>
/// PC fluid-test controls: hold left mouse to pour, C to clear, P to save PNG.
/// Attach beside LatteFluidSimulator. Works with a RawImage preview (preferred)
/// or maps the Game view directly to [0, 1] UV if no preview is assigned.
/// </summary>
[RequireComponent(typeof(LatteFluidSimulator))]
public class LatteFluidMouseInput : MonoBehaviour
{
    [SerializeField] private RawImage previewImage;
    [SerializeField] private Camera inputCamera;
    [SerializeField, Range(0.1f, 3f)] private float strength = 1f;
    private LatteFluidSimulator simulator;
    private Vector2 lastUV;
    private bool hasLastUV;

    private void Awake()
    {
        simulator = GetComponent<LatteFluidSimulator>();
    }

    private void Start()
    {
        if (previewImage != null)
            previewImage.texture = simulator.OutputTexture;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.C)) simulator.ResetFluid();
        if (Input.GetKeyDown(KeyCode.P)) SavePNG();

        if (!Input.GetMouseButton(0)) { hasLastUV = false; return; }

        Vector2 uv;
        if (previewImage != null)
        {
            RectTransform rect = previewImage.rectTransform;
            Vector2 localPoint;
            Camera eventCamera = previewImage.canvas != null &&
                previewImage.canvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : inputCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rect, Input.mousePosition, eventCamera, out localPoint))
            {
                hasLastUV = false;
                return;
            }
            Rect region = rect.rect;
            uv = Rect.PointToNormalized(region, localPoint);
        }
        else
        {
            Vector3 pos = Input.mousePosition;
            uv = new Vector2(pos.x / Mathf.Max(1, Screen.width),
                             pos.y / Mathf.Max(1, Screen.height));
        }

        if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f ||
            (uv - Vector2.one * 0.5f).sqrMagnitude > 0.25f)
        {
            hasLastUV = false;
            return;
        }

        Vector2 motion = hasLastUV
            ? (uv - lastUV) / Mathf.Max(Time.deltaTime, 0.001f)
            : Vector2.zero;
        simulator.Inject(uv, motion, strength);
        lastUV = uv;
        hasLastUV = true;
    }

    private void SavePNG()
    {
        Texture2D texture = simulator.OutputTexture;
        if (texture == null) { Debug.LogWarning("Fluid texture is not ready."); return; }
        string folder = Path.Combine(Application.persistentDataPath, "LatteArt_Fluid");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder,
            "Fluid_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
        File.WriteAllBytes(path, texture.EncodeToPNG());
        Debug.Log("[Fluid Test] PNG saved: " + path);
    }
}
