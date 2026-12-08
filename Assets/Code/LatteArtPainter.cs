
using UnityEngine;

public class LatteArtPainter : MonoBehaviour
{
    [Header("Drawing Texture")]
    [SerializeField] private int textureSize = 1024;

    [Header("Surface Renderer")]
    [SerializeField] private Renderer latteSurfaceRenderer;

    [Header("Brush Settings")]
    [SerializeField, Range(0.001f, 0.1f)]
    private float brushSize = 0.025f;

    [SerializeField]
    private Color brushColor =
        new Color(1f, 0.95f, 0.85f, 1f);

    [Header("Dynamic Brush Size - Tilt")]
    [SerializeField] private bool useDynamicBrushSize = true;

    [SerializeField, Range(0.005f, 0.1f)]
    private float minBrushSize = 0.015f;

    [SerializeField, Range(0.005f, 0.1f)]
    private float maxBrushSize = 0.055f;

    [SerializeField] private float minPourAngle = 45f;
    [SerializeField] private float maxPourAngle = 90f;

    [Header("Dynamic Brush Size - Height")]
    [SerializeField] private bool useHeightBrushSize = true;

    [SerializeField] private Transform pourPoint;

    [SerializeField] private float nearSurfaceDistance = 0.05f;
    [SerializeField] private float farSurfaceDistance = 0.35f;

    [SerializeField] private float nearBrushMultiplier = 1.5f;
    [SerializeField] private float farBrushMultiplier = 0.5f;

    [Header("Milk Surface Visibility")]
    [SerializeField] private bool useHeightVisibility = true;

    // 이 거리 이하면 흰색 패턴이 생성됨
    [SerializeField] private float fullVisibilityDistance = 0.05f;

    // 이 거리 이상이면 표면에 패턴이 남지 않음
    [SerializeField] private float noVisibilityDistance = 0.25f;

    // 드로잉을 허용하는 최소 가시도
    [SerializeField, Range(0f, 1f)]
    private float minPaintVisibility = 0.15f;

    [Header("VR Height Tolerance")]
    [SerializeField, Min(1f)] private float vrHeightMultiplier = 1.5f;
    private bool vrHeightMode;
    public void SetVRHeightMode(bool enabled) { vrHeightMode = enabled; }
    private float HeightScale => vrHeightMode ? Mathf.Max(1f, vrHeightMultiplier) : 1f;

    [Header("Pouring Input")]
    [SerializeField] private MilkPourController milkPourController;
    [SerializeField] private LatteSurfaceMesh latteSurfaceMesh;

    private RenderTexture drawingTexture;
    private Texture2D brushTexture;

    private static readonly int LatteArtTextureID =
        Shader.PropertyToID("_LatteArtTexture");

    [Header("Brush Interpolation")]
    [SerializeField] private bool useBrushInterpolation = true;

    [SerializeField, Range(0.1f, 1f)]
    private float brushSpacing = 0.3f;

    private Vector2 previousUV;
    private bool hasPreviousUV = false;

    [Header("Milk Foam Expansion")]
    [SerializeField] private bool useFoamExpansion = true;

    // 같은 위치에 머무를수록 거품이 커지는 속도
    [SerializeField] private float expansionSpeed = 0.8f;

    // 기본 브러시 크기에 곱할 최대 확산 배율
    [SerializeField] private float maxExpansionMultiplier = 4f;

    // 같은 위치로 판단할 UV 거리
    [SerializeField] private float stationaryThreshold = 0.015f;

    // 움직이면 누적 확산량이 줄어드는 속도
    [Header("Foam Expansion Size")]
    [SerializeField] private float maxFoamBrushSize = 0.45f;
    [Header("Foam Expansion Reset")]
    [SerializeField] private float tiltResetThreshold = 3f;

    private float previousPourAngle;
    private bool hasPreviousPourAngle;


    private float foamExpansion = 0f;

    [Header("Heart Controller")]
    [SerializeField] private LatteHeartController heartController;

    [Header("Heart Foam Mask")]
    [SerializeField] private bool useHeartFoamMask = true;

    private RenderTexture heartFoamTexture;

    public RenderTexture HeartFoamTexture => heartFoamTexture;

    public RenderTexture DrawingTexture => drawingTexture;

    private RenderTexture baseDrawingTexture;
    private RenderTexture heartCandidateTexture;

    [Header("Heart Shape")]
    [SerializeField] private float heartSizeMultiplier = 1.4f;

    [Header("Motion Reactive Heart (experimental)")]
    [SerializeField] private bool useMotionReactiveHeart = false;
    [SerializeField] private float referenceFinishDistanceUV = 0.18f;
    [SerializeField] private float referenceFinishSpeedUV = 0.4f;
    [SerializeField] private float lateralSensitivity = 2f;
    private bool heartRendered = false;
    public enum PatternMode { Heart, Rosetta }
    [SerializeField] private PatternMode patternMode;
    public void SetPatternMode(PatternMode mode) { patternMode=mode; ClearDrawing(); }
    private readonly System.Collections.Generic.List<Vector2> rosettaTurns = new System.Collections.Generic.List<Vector2>();
    private Vector2 rosettaStart, rosettaPrevious, rosettaExtreme;
    private bool rosettaStarted, rosettaFinished;
    private int rosettaSign;
    private float rosettaTravel;
    [SerializeField] private float rosettaWiggleThreshold=0.025f;
    [SerializeField] private float rosettaFinishHeight=0.12f;
    private float rosettaDirection;
    private Vector2 rosettaAxis = Vector2.up;
    private bool rosettaAxisLocked;
    private float rosettaLastLeafDistance;
    private void UpdateRosetta()
    {
        if (!milkPourController.IsHittingSurface) { rosettaSign=0; return; }
        if(rosettaFinished) return;
        Vector3 hit=milkPourController.CurrentSurfacePoint;
        Vector2 uv=latteSurfaceMesh.WorldToSurfaceUV(hit);
        float height=pourPoint!=null?Mathf.Max(0,pourPoint.position.y-hit.y):0;
        if(rosettaTurns.Count>=4 && height>=Mathf.Max(rosettaFinishHeight,fullVisibilityDistance+0.12f)*HeightScale) {
            if(Vector2.Distance(uv,rosettaPrevious)>=0.045f) {
                RenderRosettaShape(true); rosettaFinished=true;
            }
            return;
        }
        float visibility=CalculatePaintVisibility(hit);
        if(Time.frameCount%60==0) Debug.Log($"[Rosetta] UV={uv} height={height:F3} visibility={visibility:F2} turns={rosettaTurns.Count}");
        if(visibility<minPaintVisibility) return;
        if(!rosettaStarted) {
            rosettaStarted=true; rosettaStart=rosettaPrevious=rosettaExtreme=uv;
            rosettaAxis=Vector2.up; rosettaAxisLocked=false;
            RenderRosettaShape(false);
        }
        if(!rosettaAxisLocked) {
            Vector2 travel=uv-rosettaStart;
            if(Mathf.Abs(travel.y)>=0.035f) {
                rosettaAxis=new Vector2(0,Mathf.Sign(travel.y));
                rosettaAxisLocked=true;
                RenderRosettaShape(false);
            }
        }
        Vector2 lateral=new Vector2(rosettaAxis.y,-rosettaAxis.x);
        float dx=Vector2.Dot(uv-rosettaExtreme,lateral);
        if(rosettaSign==0 && Mathf.Abs(dx)>=rosettaWiggleThreshold) { rosettaSign=dx>0?1:-1; rosettaExtreme=uv; }
        else if(rosettaSign!=0) {
            if(dx*rosettaSign>0) rosettaExtreme=uv;
            else if(dx*rosettaSign<=-rosettaWiggleThreshold) {
                if(rosettaTurns.Count<16) {
                    rosettaTurns.Add(rosettaExtreme);
                    rosettaTravel=Mathf.Max(rosettaTravel,Mathf.Abs(Vector2.Dot(uv-rosettaStart,rosettaAxis)));
                    RenderRosettaShape(false);
                    Debug.Log("Rosetta turns: "+rosettaTurns.Count);
                }
                rosettaSign=-rosettaSign; rosettaExtreme=uv;
            }
        }
        rosettaPrevious=uv;
    }
    private void RenderRosettaShape(bool finish)
    {
        const int n=256;
        int pairs=Mathf.Clamp((rosettaTurns.Count+1)/2,0,8);
        float width=0.20f;
        for(int i=0;i<rosettaTurns.Count;i++) width=Mathf.Max(width,Mathf.Abs(rosettaTurns[i].x-rosettaStart.x)*2.2f);
        width=Mathf.Clamp(width,0.20f,0.48f);
        float length=Mathf.Clamp(0.12f+pairs*0.042f+rosettaTravel*0.25f,0.12f,0.48f);
        var tex=new Texture2D(n,n,TextureFormat.RGBA32,false);
        var pixels=new Color[n*n];
        for(int y=0;y<n;y++) for(int x=0;x<n;x++) {
            float u=(x+0.5f)/n*2f-1f, v=(y+0.5f)/n;
            if(rosettaAxis.y<0) v=1f-v;
            float d=u*u/0.42f+Mathf.Pow((v-0.12f)/0.11f,2);
            float coverage=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.90f,1.04f,d));
            for(int i=0;i<pairs;i++) {
                float t=i/7f;
                float cy=0.24f+i*0.085f;
                float w=Mathf.Lerp(0.90f,0.22f,t);
                float ax=Mathf.Abs(u)/w;
                float ly=(v-cy-0.045f*ax)/0.036f;
                float q=Mathf.Pow((ax-0.44f)/0.56f,2)+ly*ly;
                coverage=Mathf.Max(coverage,1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.88f,1.08f,q)));
            }
            if(finish && v>=0.06f && v<=0.28f+(pairs-1)*0.085f)
                coverage=Mathf.Max(coverage,1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.025f,0.045f,Mathf.Abs(u))));
            Color col=brushColor; col.a*=coverage; pixels[y*n+x]=col;
        }
        tex.filterMode=FilterMode.Bilinear; tex.wrapMode=TextureWrapMode.Clamp;
        tex.SetPixels(pixels); tex.Apply();
        Debug.Log($"[Rosetta] Render pairs={pairs} width={width:F3} length={length:F3}");
        ClearLayerTexture(heartCandidateTexture);
        var previous=RenderTexture.active;
        RenderTexture.active=heartCandidateTexture;
        GL.PushMatrix(); GL.LoadPixelMatrix(0,textureSize,0,textureSize);
        float cx=Mathf.Clamp(rosettaStart.x,width/2f,1f-width/2f);
        float cy0=Mathf.Clamp(rosettaStart.y-length*(rosettaAxis.y<0?0.88f:0.12f),0f,1f-length);
        Graphics.DrawTexture(new Rect((cx-width/2f)*textureSize,cy0*textureSize,width*textureSize,length*textureSize),tex);
        GL.PopMatrix(); RenderTexture.active=previous;
        Destroy(tex); CompositeDrawingLayers();
    }

    private void Awake()
    {
        CreateDrawingTexture();
        CreateHeartFoamTexture();

        baseDrawingTexture = CreateLayerTexture("BaseDrawingTexture");
        heartCandidateTexture = CreateLayerTexture("HeartCandidateTexture");

        CreateBrush();

        if (latteSurfaceRenderer != null)
        {
            latteSurfaceRenderer.material.SetTexture(
                LatteArtTextureID,
                drawingTexture
            );

            Debug.Log("라떼아트 텍스처 연결 완료");
        }
        else
        {
            Debug.LogError(
                "LatteArtPainter: LatteSurface Renderer가 없습니다."
            );
        }
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.C))
        {
            ClearDrawing();
        }

        if (milkPourController == null || latteSurfaceMesh == null)
            return;

        if (patternMode == PatternMode.Rosetta) { UpdateRosetta(); return; }

        if (!milkPourController.IsHittingSurface)
        {
            if (heartController != null &&
                heartController.IsFoamSessionActive &&
                !heartController.IsHeartFoamStarted)
            {
                // 하트로 확정되지 않은 일반 드로잉만 보관
                CommitCandidateToBase();
            }

            if (heartController != null &&
                !heartController.HeartFinishDetected)
            {
                heartController.EndFoamSession();
            }

            hasPreviousUV = false;
            hasPreviousPourAngle = false;
            foamExpansion = 0f;
            return;
        }

        Vector3 hitPoint =
            milkPourController.CurrentSurfacePoint;

        Vector2 uv =
            latteSurfaceMesh.WorldToSurfaceUV(hitPoint);
        // 드로잉 가능 여부와 관계없이 하트 마무리 동작 추적
        if (heartController != null)
        {
            heartController.TrackFinishMotion(uv, hitPoint);

            if (heartController.HeartFinishDetected)
            {
                RenderFinishedHeart();

                hasPreviousUV = false;
                foamExpansion = 0f;

                return;
            }
        }

        // 기존 기울기 및 높이 기반 브러시 크기
        UpdateBrushSize(hitPoint);

        // 높이에 따른 표면 드로잉 여부
        float visibility = CalculatePaintVisibility(hitPoint);

        if (visibility < minPaintVisibility)
        {
            hasPreviousUV = false;
            hasPreviousPourAngle = false;
            foamExpansion = 0f;
            return;
        }

        // 같은 위치에 머무른 시간에 따른 확산 배율
        float expansionMultiplier = CalculateFoamExpansion(uv);

        // 이번 프레임에 사용할 브러시 크기
        float originalBrushSize = brushSize;

        if (useFoamExpansion)
        {
            // 우유 줄기가 얇아도 머무른 시간에 따라
            // 동일한 최대 크기까지 거품 확산
            brushSize = Mathf.Lerp(
                originalBrushSize,
                maxFoamBrushSize,
                foamExpansion
            );
        }
        else
        {
            brushSize = originalBrushSize;
        }

        // 하트가 완성되었다면 추가 드로잉 중단
        if (heartController != null &&
            heartController.HeartFinishDetected)
        {
            brushSize = originalBrushSize;
            hasPreviousUV = false;
            hasPreviousPourAngle = false;
            foamExpansion = 0f;
            return;
        }

        // 먼저 기존 우유 드로잉 실행
        PaintInterpolated(uv);
        CompositeDrawingLayers();

        // 그다음 거품 상태 및 마무리 동작 판단
        if (heartController != null)
        {
            heartController.UpdateFoam(
                uv,
                brushSize,
                foamExpansion
            );
        }

        brushSize = originalBrushSize;
    }

    private void UpdateBrushSize(Vector3 surfacePoint)
    {
        float finalBrushSize = brushSize;

        // 1. 피처 기울기에 따른 브러시 굵기
        if (useDynamicBrushSize && milkPourController != null)
        {
            float angle = Vector3.Angle(
                milkPourController.transform.up,
                Vector3.up
            );

            float t = Mathf.InverseLerp(
                minPourAngle,
                maxPourAngle,
                angle
            );

            finalBrushSize = Mathf.Lerp(
                minBrushSize,
                maxBrushSize,
                t
            );
        }

        // 2. 피처 높이에 따른 브러시 굵기
        if (useHeightBrushSize && pourPoint != null)
        {
            // 수면과 PourPoint 사이의 수직 거리
            float distance = Mathf.Abs(
                pourPoint.position.y - surfacePoint.y
            );

            float heightT = Mathf.InverseLerp(
                nearSurfaceDistance * HeightScale,
                farSurfaceDistance * HeightScale,
                distance
            );

            float multiplier = Mathf.Lerp(
                nearBrushMultiplier,
                farBrushMultiplier,
                heightT
            );

            finalBrushSize *= multiplier;
        }

        brushSize = Mathf.Clamp(
            finalBrushSize,
            0.001f,
            0.1f
        );
    }

    private void CreateDrawingTexture()
    {
        drawingTexture = new RenderTexture(
            textureSize,
            textureSize,
            0,
            RenderTextureFormat.ARGB32
        );

        drawingTexture.name = "LatteArtTexture";
        drawingTexture.filterMode = FilterMode.Bilinear;
        drawingTexture.wrapMode = TextureWrapMode.Clamp;

        drawingTexture.Create();

        ClearDrawing();

        Debug.Log("LatteArt RenderTexture 생성 완료");
    }

    private void CreateBrush()
    {
        int size = 64;

        brushTexture = new Texture2D(
            size,
            size,
            TextureFormat.RGBA32,
            false
        );

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;

                float distance = Mathf.Sqrt(
                    dx * dx + dy * dy
                );

                Color pixel = brushColor;

                pixel.a *= 1f - Mathf.SmoothStep(
                    0.85f,
                    1.0f,
                    distance
                );

                brushTexture.SetPixel(x, y, pixel);
            }
        }

        brushTexture.Apply();
    }

    public void PaintAtUV(Vector2 uv)
    {
        if (brushTexture == null)
            return;

        // 우선 모든 드로잉을 후보 레이어에 기록
        // 이후 하트 후보와 일반 드로잉을 구분할 예정
        if (heartCandidateTexture != null)
        {
            PaintToTexture(heartCandidateTexture, uv);
        }

        // 기존 하트 마스크 기록도 유지
        if (useHeartFoamMask &&
            heartFoamTexture != null &&
            heartController != null &&
            heartController.IsHeartFoamActive)
        {
            PaintToTexture(heartFoamTexture, uv);
        }

    }
    private void PaintToTexture(RenderTexture target, Vector2 uv)
    {
        if (target == null || brushTexture == null)
            return;

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;

        GL.PushMatrix();
        GL.LoadPixelMatrix(0, textureSize, 0, textureSize);

        float diameter = brushSize * textureSize;

        Rect rect = new Rect(
            uv.x * textureSize - diameter * 0.5f,
            uv.y * textureSize - diameter * 0.5f,
            diameter,
            diameter
        );

        Graphics.DrawTexture(rect, brushTexture);

        GL.PopMatrix();

        RenderTexture.active = previous;
    }

    private void PaintInterpolated(Vector2 currentUV)
    {
        if (!useBrushInterpolation || !hasPreviousUV)
        {
            PaintAtUV(currentUV);

            previousUV = currentUV;
            hasPreviousUV = true;
            return;
        }

        float distance = Vector2.Distance(previousUV, currentUV);

        float stepSize = Mathf.Max(
            brushSize * brushSpacing,
            0.001f
        );

        int steps = Mathf.CeilToInt(distance / stepSize);

        steps = Mathf.Clamp(steps, 1, 200);

        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;

            Vector2 uv = Vector2.Lerp(
                previousUV,
                currentUV,
                t
            );

            PaintAtUV(uv);
        }

        previousUV = currentUV;
        hasPreviousUV = true;
    }

    public void ClearDrawing()
    {
        ClearHeartFoamTexture();
        if (heartController != null)
        {
            heartController.ResetFoam();
        }
        hasPreviousUV = false;
        hasPreviousPourAngle = false;
        foamExpansion = 0f;
   

        if (drawingTexture == null)
            return;

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = drawingTexture;

        GL.Clear(true, true, Color.clear);

        RenderTexture.active = previous;
        ClearLayerTexture(baseDrawingTexture);
        ClearLayerTexture(heartCandidateTexture);
        heartRendered = false;
        rosettaTurns.Clear(); rosettaStarted=rosettaFinished=false; rosettaSign=0; rosettaTravel=0; rosettaDirection=0; rosettaLastLeafDistance=0; rosettaAxisLocked=false; rosettaAxis=Vector2.up;
    }

    private void OnDestroy()
    {
        if (drawingTexture != null)
        {
            drawingTexture.Release();
            Destroy(drawingTexture);
        }

        if (brushTexture != null)
        {
            Destroy(brushTexture);
        }
        if (heartFoamTexture != null)
        {
            heartFoamTexture.Release();
            Destroy(heartFoamTexture);
        }
        if (baseDrawingTexture != null)
        {
            baseDrawingTexture.Release();
            Destroy(baseDrawingTexture);
        }

        if (heartCandidateTexture != null)
        {
            heartCandidateTexture.Release();
            Destroy(heartCandidateTexture);
        }
    }

    private float CalculatePaintVisibility(Vector3 surfacePoint)
    {
        if (!useHeightVisibility || pourPoint == null)
            return 1f;

        float distance = Mathf.Max(
            0f,
            pourPoint.position.y - surfacePoint.y
        );

        float t = Mathf.InverseLerp(
            fullVisibilityDistance * HeightScale,
            noVisibilityDistance * HeightScale,
            distance
        );

        // 가까우면 1, 멀어지면 0
        return 1f - Mathf.SmoothStep(0f, 1f, t);
    }

    private float CalculateFoamExpansion(Vector2 currentUV)
    {
        if (!useFoamExpansion)
            return 1f;

        float currentAngle = 0f;

        if (milkPourController != null)
        {
            currentAngle = Vector3.Angle(
                milkPourController.transform.up,
                Vector3.up
            );
        }

        if (!hasPreviousUV || !hasPreviousPourAngle)
        {
            foamExpansion = 0f;
            previousPourAngle = currentAngle;
            hasPreviousPourAngle = true;
            return 1f;
        }

        float movement = Vector2.Distance(previousUV, currentUV);
        float angleChange = Mathf.Abs(currentAngle - previousPourAngle);

        previousPourAngle = currentAngle;

        if (movement >= stationaryThreshold ||
            angleChange >= tiltResetThreshold)
        {
            foamExpansion = 0f;
        }
        else
        {
            foamExpansion += expansionSpeed * Time.deltaTime;
        }

        foamExpansion = Mathf.Clamp01(foamExpansion);

        return Mathf.Lerp(
            1f,
            maxExpansionMultiplier,
            foamExpansion
        );
    }
    private void CreateHeartFoamTexture()
    {
        if (!useHeartFoamMask)
            return;

        heartFoamTexture = new RenderTexture(
            textureSize,
            textureSize,
            0,
            RenderTextureFormat.ARGB32
        );

        heartFoamTexture.name = "HeartFoamTexture";
        heartFoamTexture.filterMode = FilterMode.Bilinear;
        heartFoamTexture.wrapMode = TextureWrapMode.Clamp;

        heartFoamTexture.Create();

        ClearHeartFoamTexture();

        Debug.Log("Heart Foam Texture 생성 완료");
    }

    private void ClearHeartFoamTexture()
    {
        if (heartFoamTexture == null)
            return;

        RenderTexture previous = RenderTexture.active;

        RenderTexture.active = heartFoamTexture;
        GL.Clear(true, true, Color.clear);

        RenderTexture.active = previous;
    }

    private RenderTexture CreateLayerTexture(string textureName)
    {
        RenderTexture texture = new RenderTexture(
            textureSize,
            textureSize,
            0,
            RenderTextureFormat.ARGB32
        );

        texture.name = textureName;
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.Create();

        ClearLayerTexture(texture);

        return texture;
    }

    private void ClearLayerTexture(RenderTexture texture)
    {
        if (texture == null)
            return;

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = texture;

        GL.Clear(true, true, Color.clear);

        RenderTexture.active = previous;
    }
    private void CompositeDrawingLayers()
    {
        if (drawingTexture == null ||
            baseDrawingTexture == null ||
            heartCandidateTexture == null)
            return;

        // 일반 드로잉을 최종 텍스처에 복사
        Graphics.Blit(baseDrawingTexture, drawingTexture);

        // 후보 거품을 위에 합성
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = drawingTexture;

        GL.PushMatrix();
        GL.LoadPixelMatrix(0, textureSize, 0, textureSize);

        Graphics.DrawTexture(
    new Rect(0, 0, textureSize, textureSize),
    heartCandidateTexture,
    new Rect(0f, 1f, 1f, -1f),
    0, 0, 0, 0
);

        GL.PopMatrix();
        RenderTexture.active = previous;
    }
    private void CommitCandidateToBase()
    {
        if (baseDrawingTexture == null ||
            heartCandidateTexture == null)
            return;

        RenderTexture previous = RenderTexture.active;

        RenderTexture.active = baseDrawingTexture;

        GL.PushMatrix();
        GL.LoadPixelMatrix(0, textureSize, 0, textureSize);

        Graphics.DrawTexture(
            new Rect(0, 0, textureSize, textureSize),
            heartCandidateTexture,
            new Rect(0f, 1f, 1f, -1f),
            0, 0, 0, 0
        );

        GL.PopMatrix();

        RenderTexture.active = previous;

        ClearLayerTexture(heartCandidateTexture);

        CompositeDrawingLayers();
    }
    private void RenderFinishedHeart()
    {
        if (heartRendered ||
            heartController == null ||
            heartCandidateTexture == null)
            return;

        if (!heartController.HasFoamCenter)
            return;

        Vector2 center = heartController.FoamCenterUV;
        float radius = heartController.FoamRadiusUV;
        Vector2 direction = heartController.HeartFinishDirection;

        if (radius <= 0f)
            return;

        // 하트의 뾰족한 끝이 마무리 이동 방향을 향하도록 회전
        float angle = Mathf.Atan2(direction.y, direction.x)
                      + Mathf.PI * 0.5f;

        float cos = Mathf.Cos(angle);
        float sin = Mathf.Sin(angle);

        float lengthScale = 1f;
        float tipSharpness = 1f;
        float lateralWarp = 0f;
        if (useMotionReactiveHeart)
        {
            lengthScale = Mathf.Clamp(
                heartController.FinishPathDistance / Mathf.Max(0.01f, referenceFinishDistanceUV),
                0.7f, 1.5f);
            tipSharpness = Mathf.Clamp(
                heartController.FinishAverageSpeed / Mathf.Max(0.01f, referenceFinishSpeedUV),
                0.65f, 1.6f);
            lateralWarp = Mathf.Clamp(
                heartController.FinishMaxSideDeviation * lateralSensitivity, 0f, 0.22f);
        }

        const int resolution = 256;

        Texture2D heartTexture = new Texture2D(
            resolution,
            resolution,
            TextureFormat.RGBA32,
            false
        );

        heartTexture.filterMode = FilterMode.Bilinear;
        heartTexture.wrapMode = TextureWrapMode.Clamp;

        Color[] pixels = new Color[resolution * resolution];

        // 간단한 안티앨리어싱을 위한 2x2 샘플링
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float coverage = 0f;

                for (int sy = 0; sy < 2; sy++)
                {
                    for (int sx = 0; sx < 2; sx++)
                    {
                        float px = (x + (sx + 0.5f) * 0.5f)
                                   / resolution;

                        float py = (y + (sy + 0.5f) * 0.5f)
                                   / resolution;

                        float dx = (px - 0.5f) * 2.7f;
                        float dy = (py - 0.5f) * 2.7f;

                        // 회전된 좌표를 하트의 로컬 좌표로 변환
                        float localX = cos * dx + sin * dy;
                        float localY = -sin * dx + cos * dy;
                        if (useMotionReactiveHeart)
                        {
                            float tipWeight = Mathf.Clamp01((0.5f - localY) * 0.65f);
                            localX -= lateralWarp * tipWeight;
                            localY /= lengthScale;
                            localX *= Mathf.Lerp(1f, tipSharpness, tipWeight);
                        }

                        // 하트 형태를 정의하는 음함수
                        float a = localX * localX +
                                  localY * localY - 1f;

                        float shape =
                            a * a * a -
                            localX * localX *
                            localY * localY * localY;

                        if (shape <= 0f)
                            coverage += 0.25f;
                    }
                }

                Color color = brushColor;
                color.a *= coverage;

                pixels[y * resolution + x] = color;
            }
        }

        heartTexture.SetPixels(pixels);
        heartTexture.Apply();

        // 기존 원형 거품 후보 제거
        ClearLayerTexture(heartCandidateTexture);

        // 거품 반경을 기준으로 하트 크기 결정
        float diameter =
            radius * 2f * heartSizeMultiplier * textureSize;

        Rect rect = new Rect(
            center.x * textureSize - diameter * 0.5f,
            center.y * textureSize - diameter * 0.5f,
            diameter,
            diameter
        );

        RenderTexture previous = RenderTexture.active;

        RenderTexture.active = heartCandidateTexture;

        GL.PushMatrix();
        GL.LoadPixelMatrix(0, textureSize, 0, textureSize);

        Graphics.DrawTexture(rect, heartTexture);

        GL.PopMatrix();

        RenderTexture.active = previous;

        Destroy(heartTexture);

        // 최종 화면에 반영
        CompositeDrawingLayers();

        heartRendered = true;

        Debug.Log("하트 형태 생성 완료!");
    }
}
