using UnityEngine;

/// <summary>
/// Independent CPU fluid prototype. No dependency on the legacy heart renderer.
/// Simulates milk concentration and a damped velocity field inside a circular cup.
/// Intended for PC validation before considering a compute-shader backend.
/// </summary>
public class LatteFoamSimulator : MonoBehaviour
{
    [Header("Simulation")]
    [SerializeField, Range(32, 256)] private int resolution = 128;
    [SerializeField, Range(0.005f, 0.05f)] private float simulationStep = 0.016f;
    [SerializeField, Range(1, 8)] private int pressureIterations = 5;
    [SerializeField, Range(0f, 5f)] private float velocityDamping = 1.0f;
    [SerializeField, Range(0f, 1f)] private float concentrationDamping = 0.004f;
    [SerializeField, Range(0f, 0.2f)] private float diffusion = 0.005f;

    [Header("Milk injection")]
    [SerializeField, Range(0.005f, 0.15f)] private float injectionRadius = 0.095f;
    [SerializeField, Range(0f, 1f)] private float foamEdgeThreshold = 0.12f;
    [SerializeField, Range(0.1f, 15f)] private float milkRate = 7f;
    [SerializeField, Range(0f, 10f)] private float outwardPush = 8f;
    [SerializeField, Range(0f, 10f)] private float directionalPush = 3f;

    [Header("Display")]
    [SerializeField] private Renderer targetRenderer;
    [SerializeField] private string textureProperty = "_BaseMap";
    [SerializeField] private bool foamOnly = false;
    [SerializeField] private Color coffeeColor = new Color(0.18f, 0.075f, 0.035f, 1f);
    [SerializeField] private Color foamColor = new Color(0.99f, 0.92f, 0.77f, 1f);

    [Header("Surface foam")]
    [SerializeField, Range(0f, 0.2f)] private float foamDiffusion = 0.002f;
    [SerializeField, Range(0f, 1f)] private float foamDamping = 0.004f;
    [SerializeField, Range(0f, 3f)] private float foamDisplacement = 1.2f;
    [SerializeField, Range(1f, 3f)] private float foamPushRadiusScale = 1.8f;
    [SerializeField, Range(0f, 1f)] private float foamEdgePreservation = 0.8f;
    [SerializeField, Range(1f, 2f)] private float movingFoamBoost = 1.15f;
    [SerializeField, Range(0f, 2f)] private float foamDirectionalDisplacement = 0.65f;
    [SerializeField, Range(0.3f, 0.9f)] private float foamWhiteThreshold = 0.48f;
    [SerializeField, Range(0f, 1f)] private float movingRadialReduction = 0.35f;
    [SerializeField, Min(0.01f)] private float fullBoostSpeed = 0.65f;
    private float[] foam, foamNext, foamAdvected;
    private float[] milk, milkNext, vx, vy, vxNext, vyNext, pressure, pressureNext, divergence;
    private Texture2D result;
    private Color32[] pixels;
    private MaterialPropertyBlock properties;
    private int n;
    private float accumulator;
    private bool dirty;

    public Texture2D OutputTexture => result;

    private void Awake() => Initialize();

    private void Initialize()
    {
        n = Mathf.Clamp(resolution, 32, 256);
        int count = n * n;
        milk = new float[count]; milkNext = new float[count];
        foam = new float[count]; foamNext = new float[count]; foamAdvected = new float[count];
        vx = new float[count]; vy = new float[count];
        vxNext = new float[count]; vyNext = new float[count];
        pressure = new float[count]; pressureNext = new float[count];
        divergence = new float[count];
        pixels = new Color32[count];
        result = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
        result.name = "Latte Foam (Separate Surface Field)";
        result.wrapMode = TextureWrapMode.Clamp;
        result.filterMode = FilterMode.Bilinear;
        properties = new MaterialPropertyBlock();
        if (targetRenderer != null)
        {
            targetRenderer.GetPropertyBlock(properties);
            properties.SetTexture(textureProperty, result);
            targetRenderer.SetPropertyBlock(properties);
        }
        dirty = true;
        RenderOutput();
    }

    private int At(int x, int y) => y * n + x;
    private bool Inside(int x, int y)
    {
        float u = (x + 0.5f) / n - 0.5f;
        float v = (y + 0.5f) / n - 0.5f;
        return u * u + v * v <= 0.249f;
    }

    private float Sample(float[] field, float x, float y)
    {
        x = Mathf.Clamp(x, 0, n - 1);
        y = Mathf.Clamp(y, 0, n - 1);
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        int x1 = Mathf.Min(n - 1, x0 + 1), y1 = Mathf.Min(n - 1, y0 + 1);
        float tx = x - x0, ty = y - y0;
        return Mathf.Lerp(Mathf.Lerp(field[At(x0, y0)], field[At(x1, y0)], tx),
                          Mathf.Lerp(field[At(x0, y1)], field[At(x1, y1)], tx), ty);
    }

    public void Inject(Vector2 uv, Vector2 motionUVPerSecond, float intensity = 1f, float radiusScale = 1f, float pushScale = 1f, float surfaceFraction = 1f)
    {
        InjectAlongPath(uv, uv, motionUVPerSecond, intensity, radiusScale, pushScale, surfaceFraction);
    }

    public void InjectAlongPath(Vector2 from, Vector2 uv, Vector2 motionUVPerSecond, float intensity, float radiusScale, float pushScale, float surfaceFraction = 1f)
    {
        if (milk == null) return;
        if ((uv - Vector2.one * 0.5f).sqrMagnitude >= 0.25f) return;
        intensity = Mathf.Clamp01(intensity);
        float r = Mathf.Clamp(injectionRadius * radiusScale, 0.003f, 0.25f);
        float dt = Time.deltaTime > 0 ? Mathf.Min(Time.deltaTime, 0.05f) : 0.016f;
        float distance = Vector2.Distance(from, uv);
        if (distance > 0.15f) { from = uv; distance = 0f; motionUVPerSecond = Vector2.zero; }
        // Narrow moving surface pours while retaining stationary foam expansion.
        float movingRadius = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, Mathf.Max(0.13f, fullBoostSpeed), motionUVPerSecond.magnitude));
        r = Mathf.Max(0.003f, r * Mathf.Lerp(1f, 0.72f, movingRadius * Mathf.Clamp01(surfaceFraction)));
        int samples = Mathf.Clamp(Mathf.CeilToInt(distance / Mathf.Max(0.5f/n, r*0.35f)), 1, 32);
        float boost = Mathf.Lerp(1f, Mathf.Min(movingFoamBoost, 1.15f), Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.04f,fullBoostSpeed,motionUVPerSecond.magnitude)));
        for (int i = 0; i < samples; i++)
        {
            Vector2 point = samples == 1 ? uv : Vector2.Lerp(from,uv,(i+0.5f)/samples);
            if ((point - Vector2.one*0.5f).sqrMagnitude >= 0.25f) continue;
            InjectSample(point, motionUVPerSecond, intensity, r, pushScale, surfaceFraction, dt/samples, boost);
        }
        dirty = true;
    }

    private void InjectSample(Vector2 uv, Vector2 motionUVPerSecond, float intensity, float r, float pushScale, float surfaceFraction, float dt, float boost)
    {
        DisplaceFoam(uv, r, intensity * Mathf.Clamp01(surfaceFraction) * pushScale, dt, motionUVPerSecond);
        int xmin = Mathf.Max(1, Mathf.FloorToInt((uv.x - r) * n));
        int xmax = Mathf.Min(n - 2, Mathf.CeilToInt((uv.x + r) * n));
        int ymin = Mathf.Max(1, Mathf.FloorToInt((uv.y - r) * n));
        int ymax = Mathf.Min(n - 2, Mathf.CeilToInt((uv.y + r) * n));
        for (int y = ymin; y <= ymax; y++)
        for (int x = xmin; x <= xmax; x++)
        {
            if (!Inside(x, y)) continue;
            Vector2 offset = new Vector2((x + 0.5f) / n, (y + 0.5f) / n) - uv;
            float dist2 = offset.sqrMagnitude;
            if (dist2 > r * r) continue;
            float falloff = Mathf.Exp(-2.5f * dist2 / (r * r)) * (1f - Mathf.SmoothStep(0f, 1f, dist2 / (r * r)));
            int k = At(x, y);
            float deposited = milkRate * intensity * falloff * dt;
            milk[k] = Mathf.Clamp01(milk[k] + deposited);
            foam[k] = Mathf.Clamp01(foam[k] + deposited * Mathf.Clamp01(surfaceFraction) * boost);
            Vector2 radial = offset / Mathf.Max(r, 0.0001f);
            Vector2 impulse = (radial * outwardPush * pushScale + motionUVPerSecond * directionalPush) * intensity * falloff * dt;
            vx[k] += impulse.x;
            vy[k] += impulse.y;
        }
        dirty = true;
    }

    // Expand existing surface foam locally before depositing fresh foam.
    // Inverse radial mapping avoids holes from forward splatting.
    private void DisplaceFoam(Vector2 uv, float radius, float strength, float dt, Vector2 motion)
    {
        if (strength <= 0f || foamDisplacement <= 0f) return;
        float reach = radius * foamPushRadiusScale;
        float moving = Mathf.Clamp01(motion.magnitude / Mathf.Max(0.01f, fullBoostSpeed));
        float expansion = Mathf.Min(0.2f, foamDisplacement * strength * dt * Mathf.Lerp(1f, movingRadialReduction, moving));
        int xmin = Mathf.Max(1, Mathf.FloorToInt((uv.x - reach) * n));
        int xmax = Mathf.Min(n - 2, Mathf.CeilToInt((uv.x + reach) * n));
        int ymin = Mathf.Max(1, Mathf.FloorToInt((uv.y - reach) * n));
        int ymax = Mathf.Min(n - 2, Mathf.CeilToInt((uv.y + reach) * n));
        System.Array.Copy(foam, foamNext, foam.Length);
        for (int y = ymin; y <= ymax; y++)
        for (int x = xmin; x <= xmax; x++)
        {
            if (!Inside(x, y)) continue;
            Vector2 p = new Vector2((x + 0.5f) / n, (y + 0.5f) / n);
            Vector2 offset = p - uv;
            float t = offset.magnitude / reach;
            if (t >= 1f) continue;
            float weight = 1f - Mathf.SmoothStep(0f, 1f, t);
            Vector2 shift = Vector2.ClampMagnitude(motion * (foamDirectionalDisplacement * strength * dt), radius * 0.18f);
            Vector2 source = uv + offset / (1f + expansion * weight) - shift * weight;
            foamNext[At(x,y)] = Sample(foam, source.x * n - 0.5f, source.y * n - 0.5f);
        }
        Swap(ref foam, ref foamNext);
    }

    [Header("Pull-through deformation")]
    [SerializeField] private float pullRadius = 0.19f;
    [SerializeField] private float pullStrength = 4.5f;
    [SerializeField] private float mixingStrength = 0.15f;

    private float[] pullBudget;
    private float pullContactMemory;
    [SerializeField, Range(0.02f, 0.15f)] private float finishWakeRadius = 0.075f;
    [SerializeField] private float maxPullDisplacement = 0.095f;

    public void BeginPullStroke()
    {
        if (milk == null) return;
        if (pullBudget == null || pullBudget.Length != milk.Length)
            pullBudget = new float[milk.Length];
        System.Array.Clear(pullBudget, 0, pullBudget.Length);
        pullContactMemory = 0f;
    }

    // Local surface displacement by a moving thin stream, not a heart stamp.
    public void PullThrough(Vector2 from, Vector2 to, float strength)
    {
        if (foam == null) return;
        if (pullBudget == null) BeginPullStroke();
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.0001f || length > 0.15f) return;
        Vector2 direction = delta / length;
        float coreRadius = Mathf.Clamp(pullRadius, 0.02f, finishWakeRadius);
        float r = Mathf.Max(coreRadius, Mathf.Min(pullRadius, coreRadius * 1.8f));
        int xmin = Mathf.Max(1, Mathf.FloorToInt((Mathf.Min(from.x,to.x)-r)*n));
        int xmax = Mathf.Min(n-2, Mathf.CeilToInt((Mathf.Max(from.x,to.x)+r)*n));
        int ymin = Mathf.Max(1, Mathf.FloorToInt((Mathf.Min(from.y,to.y)-r)*n));
        int ymax = Mathf.Min(n-2, Mathf.CeilToInt((Mathf.Max(from.y,to.y)+r)*n));
        // Only deform when the actual stream path encounters existing foam.
        float contact = 0f;
        int samples = Mathf.Max(1, Mathf.CeilToInt(length*n*2f));
        for (int j=0; j<=samples; j++)
        {
            Vector2 q = Vector2.Lerp(from,to,(float)j/samples);
            contact = Mathf.Max(contact, Sample(foam,q.x*n-0.5f,q.y*n-0.5f));
        }
        pullContactMemory = Mathf.Max(contact, pullContactMemory * Mathf.Exp(-length / 0.045f));
        strength *= Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.04f,0.25f,pullContactMemory));
        if (strength < 0.001f) return;
        System.Array.Copy(foam, foamNext, foam.Length);
        for (int y=ymin; y<=ymax; y++)
        for (int x=xmin; x<=xmax; x++)
        {
            if (!Inside(x,y)) continue;
            Vector2 p = new Vector2((x+0.5f)/n,(y+0.5f)/n);
            Vector2 nearest = from + direction * Mathf.Clamp(Vector2.Dot(p-from,direction),0f,length);
            float distance = Vector2.Distance(p,nearest);
            if (distance >= r) continue;
            float coreWeight = 1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01(distance/coreRadius));
            float shoulderWeight = 1f-Mathf.SmoothStep(0f,1f,distance/r);
            float weight = Mathf.Max(coreWeight, shoulderWeight * 0.38f);
            // Concentrate displacement near the stream while preserving the shoulders.
            weight = weight * (0.65f + 0.35f * weight);
            int k = At(x,y);
            float remaining = Mathf.Max(0f,Mathf.Min(maxPullDisplacement,0.045f)-pullBudget[k]);
            float shift = Mathf.Min(remaining, Mathf.Min(coreRadius*0.20f,length*pullStrength*strength*weight*0.55f));
            if (shift <= 0f) continue;
            pullBudget[k] += shift;
            // The center travels faster than the shoulders, producing a tapered wake.
            Vector2 lateral = new Vector2(-direction.y, direction.x);
            float side = Vector2.Dot(p-nearest,lateral);
            // Bend the shoulders toward the stream, without widening the mixing core.
            float shoulder = Mathf.Sin(Mathf.PI * Mathf.Clamp01(Mathf.Abs(side)/r));
            float inward = Mathf.Sign(side) * shift * (0.25f * Mathf.Clamp01(Mathf.Abs(side)/r) + 0.40f * shoulder);
            Vector2 source = p-direction*shift+lateral*inward;
            float moved = Sample(foam,source.x*n-0.5f,source.y*n-0.5f);
            // A narrow mixing core reduces surface foam without erasing the whole stroke.
            float core = Mathf.Exp(-distance*distance/(coreRadius*coreRadius*0.045f));
            foamNext[At(x,y)] = Mathf.Clamp01(moved*Mathf.Exp(-mixingStrength*shift*core));
        }
        Swap(ref foam,ref foamNext);
        dirty = true;
    }

    private void Update()
    {
        if (milk == null) return;
        accumulator += Mathf.Min(Time.deltaTime, 0.05f);
        int steps = 0;
        while (accumulator >= simulationStep && steps < 4)
        {
            Simulate(simulationStep);
            accumulator -= simulationStep;
            steps++;
        }
        if (steps == 4) accumulator = 0f;
        if (dirty || steps > 0) RenderOutput();
    }

    private void Simulate(float dt)
    {
        // Semi-Lagrangian velocity advection.
        for (int y = 1; y < n - 1; y++)
        for (int x = 1; x < n - 1; x++)
        {
            int k = At(x, y);
            if (!Inside(x, y)) { vxNext[k] = 0; vyNext[k] = 0; continue; }
            float px = x - vx[k] * dt * n;
            float py = y - vy[k] * dt * n;
            vxNext[k] = Sample(vx, px, py);
            vyNext[k] = Sample(vy, px, py);
        }
        Swap(ref vx, ref vxNext); Swap(ref vy, ref vyNext);

        // Incompressibility projection with circular no-flow boundary.
        for (int y = 1; y < n - 1; y++)
        for (int x = 1; x < n - 1; x++)
        {
            int k = At(x, y);
            if (!Inside(x, y)) { divergence[k] = 0; pressure[k] = 0; continue; }
            float left = Inside(x - 1, y) ? vx[At(x - 1, y)] : 0f;
            float right = Inside(x + 1, y) ? vx[At(x + 1, y)] : 0f;
            float down = Inside(x, y - 1) ? vy[At(x, y - 1)] : 0f;
            float up = Inside(x, y + 1) ? vy[At(x, y + 1)] : 0f;
            divergence[k] = (right - left + up - down) * (0.5f * n);
            pressure[k] = 0;
        }

        for (int iteration = 0; iteration < pressureIterations; iteration++)
        {
            for (int y = 1; y < n - 1; y++)
            for (int x = 1; x < n - 1; x++)
            {
                int k = At(x, y);
                if (!Inside(x, y)) { pressureNext[k] = 0; continue; }
                float sum = 0;
                int count = 0;
                if (Inside(x-1,y)) { sum += pressure[At(x-1,y)]; count++; }
                if (Inside(x+1,y)) { sum += pressure[At(x+1,y)]; count++; }
                if (Inside(x,y-1)) { sum += pressure[At(x,y-1)]; count++; }
                if (Inside(x,y+1)) { sum += pressure[At(x,y+1)]; count++; }
                pressureNext[k] = count > 0 ? (sum - divergence[k] / (n*n)) / count : 0;
            }
            Swap(ref pressure, ref pressureNext);
        }

        float damping = Mathf.Exp(-velocityDamping * dt);
        for (int y = 1; y < n - 1; y++)
        for (int x = 1; x < n - 1; x++)
        {
            int k = At(x,y);
            if (!Inside(x,y)) { vx[k]=0; vy[k]=0; continue; }
            float lp = Inside(x-1,y) ? pressure[At(x-1,y)] : pressure[k];
            float rp = Inside(x+1,y) ? pressure[At(x+1,y)] : pressure[k];
            float dp = Inside(x,y-1) ? pressure[At(x,y-1)] : pressure[k];
            float up = Inside(x,y+1) ? pressure[At(x,y+1)] : pressure[k];
            vx[k] = (vx[k] - (rp - lp) * (0.5f * n)) * damping;
            vy[k] = (vy[k] - (up - dp) * (0.5f * n)) * damping;
            if (!Inside(x-1,y) || !Inside(x+1,y)) vx[k] = 0;
            if (!Inside(x,y-1) || !Inside(x,y+1)) vy[k] = 0;
        }

        // First pass for bounded MacCormack surface transport.
        for (int y = 1; y < n-1; y++)
        for (int x = 1; x < n-1; x++)
        {
            int k = At(x,y);
            foamAdvected[k] = Inside(x,y)
                ? Sample(foam, x - vx[k]*dt*n, y - vy[k]*dt*n) : 0f;
        }

        // Advect milk, then introduce a small local diffusion.
        for (int y = 1; y < n-1; y++)
        for (int x = 1; x < n-1; x++)
        {
            int k = At(x,y);
            if (!Inside(x,y)) { milkNext[k] = 0; foamNext[k] = 0; continue; }
            float px = x - vx[k] * dt * n;
            float py = y - vy[k] * dt * n;
            float moved = Sample(milk, px, py);
            float neighbors = 0; int count = 0;
            if (Inside(x-1,y)) {neighbors+=milk[At(x-1,y)];count++;}
            if (Inside(x+1,y)) {neighbors+=milk[At(x+1,y)];count++;}
            if (Inside(x,y-1)) {neighbors+=milk[At(x,y-1)];count++;}
            if (Inside(x,y+1)) {neighbors+=milk[At(x,y+1)];count++;}
            float mix = count > 0 ? neighbors / count : moved;
            milkNext[k] = Mathf.Clamp01(Mathf.Lerp(moved, mix, diffusion) * Mathf.Exp(-concentrationDamping * dt));
            float movedFoam = foamAdvected[k];
            // Reverse transport estimates interpolation loss. Limit the correction
            // to the original donor neighborhood to avoid artificial overshoots.
            float reverse = Sample(foamAdvected, x + vx[k]*dt*n, y + vy[k]*dt*n);
            float corrected = movedFoam + 0.5f * (foam[k] - reverse);
            float sx = Mathf.Clamp(px, 0f, n-1f);
            float sy = Mathf.Clamp(py, 0f, n-1f);
            int x0 = Mathf.FloorToInt(sx), y0 = Mathf.FloorToInt(sy);
            int x1 = Mathf.Min(n-1,x0+1), y1 = Mathf.Min(n-1,y0+1);
            float a = foam[At(x0,y0)], b = foam[At(x1,y0)];
            float c = foam[At(x0,y1)], d = foam[At(x1,y1)];
            float lo = Mathf.Min(Mathf.Min(a,b),Mathf.Min(c,d));
            float hi = Mathf.Max(Mathf.Max(a,b),Mathf.Max(c,d));
            movedFoam = Mathf.Lerp(movedFoam, Mathf.Clamp(corrected,lo,hi), foamEdgePreservation);
            float foamNeighbors = 0f;
            if (Inside(x-1,y)) foamNeighbors += foam[At(x-1,y)];
            if (Inside(x+1,y)) foamNeighbors += foam[At(x+1,y)];
            if (Inside(x,y-1)) foamNeighbors += foam[At(x,y-1)];
            if (Inside(x,y+1)) foamNeighbors += foam[At(x,y+1)];
            float foamMix = count > 0 ? foamNeighbors / count : movedFoam;
            foamNext[k] = Mathf.Clamp01(Mathf.Lerp(movedFoam, foamMix, foamDiffusion) * Mathf.Exp(-foamDamping * dt));
        }
        Swap(ref milk, ref milkNext);
        Swap(ref foam, ref foamNext);
        dirty = true;
    }

    private static void Swap(ref float[] a, ref float[] b) { float[] tmp = a; a = b; b = tmp; }

    private void RenderOutput()
    {
        if (!dirty) return;
        Color bg = coffeeColor, fg = foamColor;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            int k = At(x,y);
            float amount = Inside(x,y) ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(foamEdgeThreshold, Mathf.Max(foamEdgeThreshold + 0.05f, foamWhiteThreshold), foam[k])) : 0f;
            Color c = foamOnly ? fg : Color.Lerp(bg, fg, amount);
            c.a = Inside(x,y) ? (foamOnly ? amount : 1f) : 0f;
            pixels[k] = c;
        }
        result.SetPixels32(pixels);
        result.Apply(false, false);
        dirty = false;
    }

    public void BindSurfaceTexture(Texture texture)
    {
        if (targetRenderer == null || texture == null) return;
        if (properties == null) properties = new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(properties);
        properties.SetTexture(textureProperty, texture);
        targetRenderer.SetPropertyBlock(properties);
    }

    public void ResetFluid()
    {
        if (milk == null) return;
        System.Array.Clear(milk,0,milk.Length);
        System.Array.Clear(milkNext,0,milkNext.Length);
        System.Array.Clear(foam,0,foam.Length);
        System.Array.Clear(foamNext,0,foamNext.Length);
        System.Array.Clear(foamAdvected,0,foamAdvected.Length);
        System.Array.Clear(vx,0,vx.Length);
        System.Array.Clear(vy,0,vy.Length);
        System.Array.Clear(vxNext,0,vxNext.Length);
        System.Array.Clear(vyNext,0,vyNext.Length);
        System.Array.Clear(pressure,0,pressure.Length);
        System.Array.Clear(pressureNext,0,pressureNext.Length);
        System.Array.Clear(divergence,0,divergence.Length);
        accumulator=0f;
        dirty=true;
        RenderOutput();
    }

    private void OnDestroy()
    {
        if (result != null) Destroy(result);
    }
}
