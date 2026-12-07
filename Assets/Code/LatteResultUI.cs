using UnityEngine;
using UnityEngine.UI;
using TMPro;
public class LatteResultUI : MonoBehaviour
{
    [SerializeField] private GameObject panel;
    [SerializeField] private RawImage referenceImage, drawingImage;
    [SerializeField] private TMP_Text scoreText, statusText;
    [SerializeField] private TMP_Text[] metricLabels, metricValues;
    [SerializeField] private Slider[] metricBars;
    [SerializeField] private TMP_Text feedbackText;
    public void Show(Texture reference, Texture drawing, LatteImageEvaluator.Result result, string path, string pattern)
    {
        if(referenceImage != null) { referenceImage.texture = reference; referenceImage.gameObject.SetActive(reference != null); }
        if(drawingImage != null) drawingImage.texture = drawing;
        if(scoreText != null) scoreText.text = result != null ? $"{result.totalScore:F1} / 100" : pattern;
        if(statusText != null) statusText.text = "PNG saved: " + System.IO.Path.GetFileName(path);
        for(int i=0;i<4;i++) {
            bool visible=result!=null;
            if(metricLabels!=null && i<metricLabels.Length && metricLabels[i]!=null) { metricLabels[i].gameObject.SetActive(visible); if(visible) metricLabels[i].text=result.labels[i]; }
            if(metricValues!=null && i<metricValues.Length && metricValues[i]!=null) { metricValues[i].gameObject.SetActive(visible); if(visible) metricValues[i].text=$"{result.scores[i]:F1}"; }
            if(metricBars!=null && i<metricBars.Length && metricBars[i]!=null) { metricBars[i].gameObject.SetActive(visible); if(visible) { metricBars[i].minValue=0; metricBars[i].maxValue=100; metricBars[i].value=result.scores[i]; metricBars[i].interactable=false; } }
        }
        if(feedbackText!=null) feedbackText.text=result!=null?result.feedback:"제작 이미지가 저장되었습니다.";
        if(panel != null) panel.SetActive(true);
    }
    public void Hide() { if(panel != null) panel.SetActive(false); }
}