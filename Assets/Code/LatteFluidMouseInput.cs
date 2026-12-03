using UnityEngine;

/// <summary>
/// PC-only, independent fluid test. Attach next to LatteFluidSimulator.
/// Uses the viewport plane from a camera for mouse injection, not the legacy pitcher.
/// </summary>
[RequireComponent(typeof(LatteFluidSimulator))]
public class LatteFluidMouseInput : MonoBehaviour
{
    [SerializeField] private Camera inputCamera;
    [SerializeField] private Renderer previewRenderer;
    [SerializeField] private bool usePreviewRendererRaycast = false;
    [SerializeField, Range(0.1f, 3f)] private float strength = 1f;
    private LatteFluidSimulator simulator;
    private Vector2 lastUV;
    private bool hasLastUV;

    private void Awake()
    {
        simulator = GetComponent<LatteFluidSimulator>();
        if (inputCamera == null) inputCamera = Camera.main;
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.C)) simulator.ResetFluid();
        if (inputCamera == null) return;
        if (!Input.GetMouseButton(0)) { hasLastUV = false; return; }

        Vector2 uv;
        if (usePreviewRendererRaycast && previewRenderer != null)
        {
            Ray ray = inputCamera.ScreenPointToRay(Input.mousePosition);
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 100f) || hit.collider == null ||
                hit.collider.gameObject != previewRenderer.gameObject)
            { hasLastUV = false; return; }
            uv = hit.textureCoord;
        }
        else
        {
            // Easy test with a Game-view-wide preview: mouse position maps to UV.
            Vector3 pos = Input.mousePosition;
            uv = new Vector2(pos.x / Screen.width, pos.y / Screen.height);
        }

        if ((uv - Vector2.one * 0.5f).sqrMagnitude > 0.25f) { hasLastUV = false; return; }
        Vector2 motion = hasLastUV ? (uv - lastUV) / Mathf.Max(Time.deltaTime, 0.001f) : Vector2.zero;
        simulator.Inject(uv, motion, strength);
        lastUV = uv;
        hasLastUV = true;
    }
}
