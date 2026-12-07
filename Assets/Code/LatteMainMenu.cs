using UnityEngine;
using UnityEngine.SceneManagement;
public class LatteMainMenu : MonoBehaviour
{
    [SerializeField] private string practiceScene = "LattePlay_Practice";
    [SerializeField] private string heartScene = "LattePlay_Heart";
    [SerializeField] private string rosettaScene = "LattePlay_Rosetta";
    public void StartPractice() => Load(practiceScene);
    public void StartHeart() => Load(heartScene);
    public void StartRosetta() => Load(rosettaScene);
    public void QuitGame() => Application.Quit();
    private void Load(string scene)
    {
        if (Application.CanStreamedLevelBeLoaded(scene)) SceneManager.LoadScene(scene);
        else Debug.LogError("Scene not registered: " + scene);
    }
}