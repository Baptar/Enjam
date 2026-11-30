using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class MenuManager : MonoBehaviour
{
    [Header("Set in Inspector")]
    [SerializeField] private CanvasGroup mainMenu;
    [SerializeField] private CanvasGroup settingsMenu;
    [SerializeField] private CanvasGroup mainSettingsPanel;
    [SerializeField] private Button languageButton;
    [SerializeField] private Button vsyncButton;
    [SerializeField] private Button sensibilityButton;
    [SerializeField] private GameObject sensibilityScrollbar;
    [SerializeField] private SettingsManager settingsManager;
    [SerializeField] private InputManager inputManager;
    [SerializeField] private InputActionReference backAction;
    [SerializeField] private GameObject backButton;
    [SerializeField] private GameObject settingsButton;
    
    private PanelState panelState;
    
    public PanelState PanelState { get => panelState; set => panelState = value; }

    private void Start()
    {
        SetPanel(PanelState.Main);
        inputManager.GameState = GameState.Menus;
        
        backAction.action.Enable();
    }
    
    public static void ShowCanvasGroup(bool show, CanvasGroup canvasGroup)
    {
        canvasGroup.alpha = show ? 1 : 0;
        canvasGroup.blocksRaycasts = show;
        canvasGroup.interactable = show;
    }
    
    public void SetPanel(PanelState state)
    {
        ShowCanvasGroup(state == PanelState.Main, mainMenu);
        ShowCanvasGroup(state == PanelState.SettingsMain, mainSettingsPanel);
        
        ShowCanvasGroup(state != PanelState.Main, settingsMenu);
        settingsManager.ResetAllScrollbarButtons();

        panelState = state;
    }
    
    private void Update()
    {
        if (backAction.action.WasPerformedThisFrame() && PanelState == PanelState.SettingsMain)
        {
            Debug.Log("BACK BUTTON");
            if (InputManager.Instance.GetSelected() != backButton )
            {
                InputManager.Instance.SetSelected(backButton);
                settingsManager.ResetAllScrollbarButtons();
                FMODUnity.RuntimeManager.PlayOneShot("event:/UI/UI_Back");
            }
            else
            {
                FMODUnity.RuntimeManager.PlayOneShot("event:/UI/UI_Back");
                settingsManager.ResetAllScrollbarButtons();
                SetPanel(PanelState.Main);
                InputManager.Instance.SetSelected(settingsButton);
            }
        }
    }
}
