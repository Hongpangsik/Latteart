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
}