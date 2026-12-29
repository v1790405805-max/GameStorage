using UnityEngine;

public class MainMenuUI : MonoBehaviour
{
    [SerializeField] private GameObject menuContainer;
    [SerializeField] private SaveMenuUI slots;

    private void Start()
    {
        SaveManager.OpenMenu();
        slots.Initialize(menuContainer);
    }

    public void OnStartGameClicked() => slots.Open(true);
    public void OnContinueClicked() => slots.Open(false);
}
