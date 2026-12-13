using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;


public class SceneLoadCS : MonoBehaviour
{
    public static SceneLoadCS sneneLoad;
    public GameObject BackGround;
    public TMP_Text text;
    public Image image;
    private void Awake()
    {
        sneneLoad = this;


    }
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
   public void LoadReadyGame()
    {
        StartCoroutine(ELoadReadyGame());
    }
    IEnumerator ELoadReadyGame()
    {
        BackGround.SetActive(true);
        AsyncOperation operation = SceneManager.LoadSceneAsync("ReadyGame");

        operation.allowSceneActivation = false;

        while (!operation.isDone)
        {
            image.fillAmount = operation.progress;

            text.text = operation.progress * 100 + "%";

            if (operation.progress >= 0.9f)
            {
                image.fillAmount = 1;
                text.text = 100 + "%";
                operation.allowSceneActivation = true;
            }
            yield return null;
        }
    }
}
