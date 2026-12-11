using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

/// <summary>
/// Orchestrates the settings menu tabs and panel navigation.
/// Responsible for caching navigation UI elements, toggling active tab panels, handling L1/R1 and arrow tab cycling,
/// and delegating tab-specific logic to <see cref="ISettingsTab"/> implementations (<see cref="AudioSettingsTab"/>, <see cref="VideoSettingsTab"/>, <see cref="ColorSettingsTab"/>).
/// Interacts with <see cref="UIDocument"/>, <see cref="InputDeviceTracker"/>, and Unity <see cref="LocalizationSettings"/>.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class ConfigManager : MonoBehaviour
{
    #region Inspector Fields

    /// <summary>
    /// Sprite overlay reference used by <see cref="VideoSettingsTab"/> to adjust visual contrast.
    /// </summary>
    [Header("Video")]
    [Tooltip("Overlay used to apply visual contrast.")]
    [SerializeField] private SpriteRenderer contrastOverlaySprite;

    #endregion

    #region Private Fields

    private UIDocument uiDocument;
    private VisualElement root;
    private VisualElement configContainer;
    private VisualElement rgbOverlay;

    private Button btnTabPrev;
    private Button btnTabNext;
    private Button btnTabColors;
    private Button btnTabAudio;
    private Button btnTabVideo;
    private Button btnTabControls;
    private Button btnBack;

    private VisualElement panelColor;
    private VisualElement panelAudio;
    private VisualElement panelVideo;
    private VisualElement panelControls;

    /// <summary>Ordered list of tab panels matching their left-to-right visual order.</summary>
    private readonly List<VisualElement> panels = new();

    /// <summary>Ordered list of tab buttons matching <see cref="panels"/>.</summary>
    private readonly List<Button> tabButtons = new();

    /// <summary>List of active <see cref="ISettingsTab"/> module implementations.</summary>
    private readonly List<ISettingsTab> tabs = new();

    private int activeTabIndex;

    private AudioSettingsTab audioTab;
    private VideoSettingsTab videoTab;
    private ColorSettingsTab colorTab;

    #endregion

    #region Unity Lifecycle

    /// <summary>
    /// Initializes required component references (<see cref="UIDocument"/>).
    /// </summary>
    private void Awake()
    {
        uiDocument = GetComponent<UIDocument>();
    }

    /// <summary>
    /// Extracts UI root element, caches panels, initializes tab modules, registers UI and device callbacks,
    /// displays the default Video tab, and subscribes to locale changes.
    /// </summary>
    private void OnEnable()
    {
        if (uiDocument == null)
            return;

        root = uiDocument.rootVisualElement;

        CachePanels();
        InitTabs();
        RegisterCallbacks();
        UpdateTabArrowPrompts();

        ShowTab(panelVideo);

        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    /// <summary>
    /// Unregisters UI, device, and localization callbacks to prevent memory leaks.
    /// </summary>
    private void OnDisable()
    {
        UnregisterCallbacks();

        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    /// <summary>
    /// Handles gamepad L1/R1 (shoulder) input to cycle between configuration tabs while the settings menu is visible.
    /// </summary>
    private void Update()
    {
        if (RebindManager.IsAnyRebindActive) return;
        if (!IsConfigVisible()) return;
        if (IsRgbOverlayOpen()) return;

        Gamepad gamepad = Gamepad.current;
        if (gamepad == null) return;

        if (gamepad.leftShoulder.wasPressedThisFrame)
        {
            SwitchTabByOffset(-1, focusTabContent: true);
        }
        else if (gamepad.rightShoulder.wasPressedThisFrame)
        {
            SwitchTabByOffset(1, focusTabContent: true);
        }
    }

    #endregion

    #region Public API

    /// <summary>
    /// Checks whether the custom RGB color modal overlay is currently visible.
    /// </summary>
    /// <returns>True if the RGB overlay is open.</returns>
    public bool IsRgbOverlayOpen()
    {
        return rgbOverlay != null && rgbOverlay.resolvedStyle.display != DisplayStyle.None;
    }

    /// <summary>
    /// Closes the RGB color modal overlay if it is currently open.
    /// </summary>
    /// <returns>True if the overlay was open and closed; otherwise false.</returns>
    public bool TryCloseRgbOverlay()
    {
        if (!IsRgbOverlayOpen()) return false;

        rgbOverlay.style.display = DisplayStyle.None;
        FocusActiveTab();
        return true;
    }

    /// <summary>
    /// Moves UI focus to the currently active tab button so gamepad users can immediately navigate the settings panel.
    /// </summary>
    public void FocusActiveTab()
    {
        if (activeTabIndex >= 0 && activeTabIndex < tabButtons.Count && tabButtons[activeTabIndex] != null)
        {
            tabButtons[activeTabIndex].Focus();
        }
    }

    #endregion

    #region Event Handlers

    /// <summary>
    /// Callback triggered when the active localization locale is changed.
    /// </summary>
    private void OnLocaleChanged(Locale newLocale)
    {
        foreach (var tab in tabs)
            tab.OnLocaleChanged();
    }

    /// <summary>
    /// Updates the left/right tab arrow button labels whenever the active input device changes.
    /// </summary>
    private void OnInputDeviceChanged(InputDeviceType _)
    {
        UpdateTabArrowPrompts();
    }

    #endregion

    #region UI Initialization & Caching

    /// <summary>
    /// Queries and caches navigation buttons, arrow buttons, and panel visual elements from UI root.
    /// </summary>
    private void CachePanels()
    {
        configContainer = root.Q<VisualElement>("ConfigContainer");
        rgbOverlay = root.Q<VisualElement>("RGBOverlay");

        btnTabPrev = root.Q<Button>("BtnTabPrev");
        btnTabNext = root.Q<Button>("BtnTabNext");
        btnTabColors = root.Q<Button>("BtnTabColors");
        btnTabAudio = root.Q<Button>("BtnTabAudio");
        btnTabVideo = root.Q<Button>("BtnTabVideo");
        btnTabControls = root.Q<Button>("BtnTabControls");
        btnBack = root.Q<Button>("BtnBack");

        panelColor = root.Q<VisualElement>("PanelColor");
        panelAudio = root.Q<VisualElement>("PanelAudio");
        panelVideo = root.Q<VisualElement>("PanelVideo");
        panelControls = root.Q<VisualElement>("PanelControls");

        panels.Clear();
        panels.Add(panelColor);
        panels.Add(panelAudio);
        panels.Add(panelVideo);
        panels.Add(panelControls);

        tabButtons.Clear();
        tabButtons.Add(btnTabColors);
        tabButtons.Add(btnTabAudio);
        tabButtons.Add(btnTabVideo);
        tabButtons.Add(btnTabControls);
    }

    /// <summary>
    /// Instantiates delegated settings tab modules and initializes them with the root visual element.
    /// </summary>
    private void InitTabs()
    {
        audioTab = new AudioSettingsTab();
        videoTab = new VideoSettingsTab(contrastOverlaySprite);
        colorTab = new ColorSettingsTab();

        tabs.Clear();
        tabs.Add(audioTab);
        tabs.Add(videoTab);
        tabs.Add(colorTab);

        foreach (var tab in tabs)
            tab.Init(root);
    }

    #endregion

    #region Callback Registration

    /// <summary>
    /// Registers click event handlers for tab buttons, arrow buttons, device tracker, and delegated tabs.
    /// </summary>
    private void RegisterCallbacks()
    {
        if (btnTabPrev != null) btnTabPrev.clicked += OnPrevTabClicked;
        if (btnTabNext != null) btnTabNext.clicked += OnNextTabClicked;
        if (btnTabColors != null) btnTabColors.clicked += ShowColorsTab;
        if (btnTabAudio != null) btnTabAudio.clicked += ShowAudioTab;
        if (btnTabVideo != null) btnTabVideo.clicked += ShowVideoTab;
        if (btnTabControls != null) btnTabControls.clicked += ShowControlsTab;
        if (btnBack != null) btnBack.clicked += OnBackClicked;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.OnDeviceChanged += OnInputDeviceChanged;

        foreach (var tab in tabs)
            tab.RegisterCallbacks();
    }

    /// <summary>
    /// Unregisters all UI and device tracker callbacks.
    /// </summary>
    private void UnregisterCallbacks()
    {
        if (btnTabPrev != null) btnTabPrev.clicked -= OnPrevTabClicked;
        if (btnTabNext != null) btnTabNext.clicked -= OnNextTabClicked;
        if (btnTabColors != null) btnTabColors.clicked -= ShowColorsTab;
        if (btnTabAudio != null) btnTabAudio.clicked -= ShowAudioTab;
        if (btnTabVideo != null) btnTabVideo.clicked -= ShowVideoTab;
        if (btnTabControls != null) btnTabControls.clicked -= ShowControlsTab;
        if (btnBack != null) btnBack.clicked -= OnBackClicked;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.OnDeviceChanged -= OnInputDeviceChanged;

        foreach (var tab in tabs)
            tab.UnregisterCallbacks();
    }

    #endregion

    #region Navigation & Tab Display

    private void OnPrevTabClicked() => SwitchTabByOffset(-1, focusTabContent: false);
    private void OnNextTabClicked() => SwitchTabByOffset(1, focusTabContent: false);
    private void ShowColorsTab() => ShowTab(panelColor);
    private void ShowAudioTab() => ShowTab(panelAudio);
    private void ShowVideoTab() => ShowTab(panelVideo);
    private void ShowControlsTab() => ShowTab(panelControls);

    /// <summary>
    /// Cycles the active configuration tab by <paramref name="delta"/> (wrapping around the ends).
    /// </summary>
    private void SwitchTabByOffset(int delta, bool focusTabContent)
    {
        if (panels.Count == 0) return;

        int nextIndex = (activeTabIndex + delta + panels.Count) % panels.Count;
        ShowTab(panels[nextIndex]);

        if (focusTabContent && nextIndex < tabButtons.Count && tabButtons[nextIndex] != null)
        {
            tabButtons[nextIndex].Focus();
        }
    }

    /// <summary>
    /// Hides all tab panels, displays the target panel, and highlights the corresponding tab button.
    /// </summary>
    private void ShowTab(VisualElement activePanel)
    {
        for (int i = 0; i < panels.Count; i++)
        {
            bool isActive = panels[i] == activePanel;
            if (panels[i] != null)
                panels[i].style.display = isActive ? DisplayStyle.Flex : DisplayStyle.None;

            if (i < tabButtons.Count && tabButtons[i] != null)
            {
                if (isActive)
                {
                    activeTabIndex = i;
                    tabButtons[i].AddToClassList("tab-button-active");
                }
                else
                {
                    tabButtons[i].RemoveFromClassList("tab-button-active");
                }
            }
        }
    }

    /// <summary>
    /// Updates the side tab-cycling buttons to show "&lt;" / "&gt;" on Keyboard/Mouse
    /// and bumper prompts (e.g. "L1" / "R1" or "LB" / "RB") on Gamepad.
    /// </summary>
    private void UpdateTabArrowPrompts()
    {
        bool isGamepad = InputDeviceTracker.Instance != null &&
                         InputDeviceTracker.Instance.CurrentDevice == InputDeviceType.Gamepad;

        if (!isGamepad)
        {
            if (btnTabPrev != null) btnTabPrev.text = "<";
            if (btnTabNext != null) btnTabNext.text = ">";
            return;
        }

        string leftLabel = "L1";
        string rightLabel = "R1";

        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            if (!string.IsNullOrWhiteSpace(gamepad.leftShoulder.shortDisplayName))
                leftLabel = gamepad.leftShoulder.shortDisplayName;
            if (!string.IsNullOrWhiteSpace(gamepad.rightShoulder.shortDisplayName))
                rightLabel = gamepad.rightShoulder.shortDisplayName;
        }

        if (btnTabPrev != null) btnTabPrev.text = leftLabel;
        if (btnTabNext != null) btnTabNext.text = rightLabel;
    }

    /// <summary>
    /// Checks whether the configuration container and all of its ancestors are currently visible in the UI hierarchy.
    /// </summary>
    private bool IsConfigVisible()
    {
        if (configContainer == null) return false;

        VisualElement current = configContainer;
        while (current != null)
        {
            if (current.ClassListContains("hidden") || current.resolvedStyle.display == DisplayStyle.None)
                return false;
            current = current.parent;
        }

        return true;
    }

    /// <summary>
    /// Navigates back from options menu to the main menu by toggling panel displays.
    /// </summary>
    private void OnBackClicked()
    {
        var panelOptions = root.Q<VisualElement>("PanelOptions");
        var panelMain = root.Q<VisualElement>("PanelMain");

        if (panelOptions != null) panelOptions.style.display = DisplayStyle.None;
        if (panelMain != null) panelMain.style.display = DisplayStyle.Flex;

        root.Q<Button>("Options")?.Focus();
    }

    #endregion

    #region Application Event Handlers

    /// <summary>
    /// Ensures all unsaved <see cref="PlayerPrefs"/> data is saved when the application quits.
    /// </summary>
    private void OnApplicationQuit()
    {
        PlayerPrefs.Save();
    }

    #endregion
}
