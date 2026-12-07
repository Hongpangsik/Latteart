using UnityEngine;
using UnityEngine.UI;
using TMPro;
public class LatteResultUI : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private RawImage referenceImage, drawingImage;
    [SerializeField] private TMP_Text scoreText, statusText;
    public void Show(Texture reference, Texture drawing, float? score, string path)
    {
        if(referenceImage != null) { referenceImage.texture = reference; referenceImage.gameObject.SetActive(reference != null); }
        if(drawingImage != null) drawingImage.texture = drawing;
        if(scoreText != null) scoreText.text = score.HasValue ? $"{score.Value:F1} / 100" : "Practice";
        if(statusText != null) statusText.text = "PNG saved: " + System.IO.Path.GetFileName(path);
        if(panel != null) panel.SetActive(true);
    }
    public void Hide() { if(panel != null) panel.SetActive(false); }
}