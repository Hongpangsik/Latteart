using UnityEngine;
using System.IO;

[RequireComponent(typeof(LatteFoamSimulator))]
public class LatteFoamPitcherInput : MonoBehaviour
{
    [SerializeField] private MilkPourController pour;
    [SerializeField] private LatteSurfaceMesh surface;
    [SerializeField] private Transform pourPoint;
    [SerializeField] private float fullVisibilityHeight = 0.5f;
    [SerializeField] private float noVisibilityHeight = 0.8f;
    [SerializeField] private float nearFoamHeight = 0.12f;
    [SerializeField] private float thinStreamHeight = 0.5f;
    [SerializeField] private float thinRadiusScale = 0.16f;
    [SerializeField, Min(1f)] private float vrHeightMultiplier = 1.5f;
    private bool vrHeightMode;
    public void SetVRHeightMode(bool enabled) { vrHeightMode = enabled; tracking = false; pullActive = false; }
    private float HeightScale => vrHeightMode ? Mathf.Max(1f, vrHeightMultiplier) : 1f;
    private LatteFoamSimulator fluid;
    private Vector2 previous;
    private bool tracking;
    private bool pullActive;

    private void Awake() { fluid = GetComponent<LatteFoamSimulator>(); }

    private void OnEnable() { tracking = false; pullActive = false; }

    private void LateUpdate()
    {
        if (Input.GetKeyDown(KeyCode.C)) { fluid.ResetFluid(); tracking = false; pullActive = false; return; }
        if (Input.GetKeyDown(KeyCode.P))
        {
            if (fluid.OutputTexture != null)
            {
                string folder = Path.Combine(Application.persistentDataPath, "LatteArt_Fluid");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "Fluid_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                File.WriteAllBytes(path, fluid.OutputTexture.EncodeToPNG());
                Debug.Log("[Fluid] PNG saved: " + path);
            }
        }
        if (pour == null || surface == null || pourPoint == null || !pour.IsHittingSurface)
        { tracking = false; pullActive = false; return; }
        Vector3 hit = pour.CurrentSurfacePoint;
        Vector2 uv = surface.WorldToSurfaceUV(hit);
        float height = Mathf.Max(0f, pourPoint.position.y - hit.y);
        float visibility = 1f - Mathf.InverseLerp(fullVisibilityHeight * HeightScale, noVisibilityHeight * HeightScale, height);
        float tilt = Vector3.Angle(pour.transform.up, Vector3.up);
        float strength = Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(45f, 90f, tilt)) * visibility;
        Vector2 motion = tracking ? Vector2.ClampMagnitude((uv - previous) / Mathf.Max(Time.deltaTime, 0.001f), 3f) : Vector2.zero;
        float lift = Mathf.InverseLerp(nearFoamHeight * HeightScale, thinStreamHeight * HeightScale, height);
        float radiusScale = Mathf.Lerp(1f, thinRadiusScale, lift);
        float surfaceStrength = strength * Mathf.Lerp(1f, 0.65f, lift);
        float pull = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.9f, lift));
        bool wantsPull = pullActive ? pull > 0.05f : pull > 0.2f;
        wantsPull &= surfaceStrength > 0.01f;
        if (wantsPull && !pullActive) fluid.BeginPullStroke();
        if (tracking && pullActive && wantsPull)
            fluid.PullThrough(previous, uv, strength * pull);
        pullActive = wantsPull;
        if (surfaceStrength > 0.01f)
            fluid.InjectAlongPath(tracking ? previous : uv, uv, motion, surfaceStrength * Mathf.Lerp(1f, 0.02f, pullActive ? Mathf.Max(0.85f, pull) : pull), radiusScale, Mathf.Lerp(1f, 0.35f, lift));
        previous = uv;
        tracking = strength > 0.01f;
    }
}
