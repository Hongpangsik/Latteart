using UnityEngine;
public static class LatteImageEvaluator
{
    public static Texture2D Capture(Texture source, int size = 0)
    {
        if (source == null) throw new System.ArgumentNullException(nameof(source));
        var previous = RenderTexture.active;
        var rt = RenderTexture.GetTemporary(size > 0 ? size : source.width, size > 0 ? size : source.height, 0, RenderTextureFormat.ARGB32);
        Texture2D result = null;
        try {
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            result = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            result.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            result.Apply();
            return result;
        } catch { if(result != null) Object.Destroy(result); throw; }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
    }
    public static float Compare(Texture reference, Texture drawing, float brightness = 0.5f, float alpha = 0.1f)
    {
        Texture2D a = null, b = null;
        try {
            a = Capture(reference,256); b = Capture(drawing,256);
            var ap = a.GetPixels(); var bp = b.GetPixels();
            int target = 0, matched = 0, extra = 0;
            for(int i=0;i<ap.Length;i++) {
                bool r = ap[i].a >= alpha && (ap[i].r+ap[i].g+ap[i].b)/3f >= brightness;
                bool u = bp[i].a >= alpha;
                if(r) { target++; if(u) matched++; }
                else if(u) extra++;
            }
            if(target == 0) throw new System.InvalidOperationException("Reference contains no milk pixels.");
            return Mathf.Clamp((100f*matched-50f*extra)/target,0f,100f);
        } finally { if(a != null) Object.Destroy(a); if(b != null) Object.Destroy(b); }
    }

    public class Result
    {
        public float totalScore;
        public string[] labels;
        public float[] scores;
        public string feedback;
    }
    public static Result Evaluate(Texture reference, Texture drawing, bool rosetta)
    {
        Texture2D a = null, b = null;
        try {
            const int n = 256;
            a = Capture(reference,n); b = Capture(drawing,n);
            var ap = a.GetPixels(); var bp = b.GetPixels();
            bool[] target = new bool[n*n], user = new bool[n*n];
            int ta=0, ua=0, overlap=0;
            Vector2 tc=Vector2.zero, uc=Vector2.zero;
            for(int i=0;i<target.Length;i++) {
                target[i]=ap[i].a>=0.1f && (ap[i].r+ap[i].g+ap[i].b)/3f>=0.5f;
                user[i]=bp[i].a>=0.1f;
                Vector2 p=new Vector2(i%n,i/n);
                if(target[i]) { ta++; tc+=p; }
                if(user[i]) { ua++; uc+=p; }
                if(target[i] && user[i]) overlap++;
            }
            if(ta==0) throw new System.InvalidOperationException("Empty reference mask.");
            float shape=100f*2f*overlap/(ta+ua);
            float area=100f*Mathf.Min(ta,ua)/Mathf.Max(ta,ua);
            tc/=ta;
            if(ua>0) uc/=ua;
            float center=ua==0?0:100f*Mathf.Clamp01(1f-Vector2.Distance(tc,uc)/(n*0.5f));
            int mirrored=0, te=0, ue=0, em=0, left=0,right=0, tl=0,tr=0;
            int stemTarget=0,stemMatch=0,stemExtra=0;
            for(int y=0;y<n;y++) for(int x=0;x<n;x++) {
                int i=y*n+x;
                int mx=Mathf.RoundToInt(2f*tc.x-x);
                if(user[i] && mx>=0 && mx<n && user[y*n+mx]) mirrored++;
                if(x<tc.x) { if(user[i]) left++; if(target[i]) tl++; }
                else { if(user[i]) right++; if(target[i]) tr++; }
                bool e=Edge(target,x,y,n), f=Edge(user,x,y,n);
                if(e) te++;
                if(f) ue++;
                if(e && f) em++;
                if(Mathf.Abs(x-tc.x)<=n*0.025f) {
                    if(target[i]) { stemTarget++; if(user[i]) stemMatch++; }
                    else if(user[i]) stemExtra++;
                }
            }
            float symmetry=ua==0?0:100f*mirrored/ua;
            float balance=ua==0?0:100f*(1f-Mathf.Abs((float)left/ua-(float)tl/ta));
            float detail=te+ue==0?0:200f*em/(te+ue);
            float stem=stemTarget==0?0:100f*2f*stemMatch/(stemTarget+stemMatch+stemExtra);
            var result=new Result();
            result.labels=rosetta?new[]{"형태 유사도","좌우 면적 균형","경계 일치도","중심 영역 일치도"}:new[]{"형태 유사도","좌우 대칭도","거품 면적 유사도","중심 위치 정확도"};
            result.scores=rosetta?new[]{shape,balance,detail,stem}:new[]{shape,symmetry,area,center};
            float[] weights=rosetta?new[]{.4f,.25f,.2f,.15f}:new[]{.4f,.3f,.2f,.1f};
            int weakest=0;
            for(int i=0;i<4;i++){result.totalScore+=result.scores[i]*weights[i];if(result.scores[i]<result.scores[weakest])weakest=i;}
            result.feedback=ua==0?"거품을 먼저 만들어 주세요.":result.totalScore>=90?"목표 패턴과 잘 일치합니다.":result.labels[weakest]+" 항목을 개선해 보세요.";
            return result;
        } finally { if(a!=null) Object.Destroy(a); if(b!=null) Object.Destroy(b); }
    }
    private static bool Edge(bool[] mask,int x,int y,int n)
    {
        int i=y*n+x;
        return mask[i] && (x==0 || y==0 || x==n-1 || y==n-1 || !mask[i-1] || !mask[i+1] || !mask[i-n] || !mask[i+n]);
    }
}
