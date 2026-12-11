using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UIElements;

#region Config Structs

/// <summary>
/// Defines a configurable input action binding setup in the rebind menu.
/// Interacts with Unity Input System <see cref="InputActionReference"/> and Unity Localization <see cref="LocalizedString"/>.
/// </summary>
[Serializable]
public struct ActionRebindSetup
{
    /// <summary>
    /// Localization key reference for the action label displayed in the UI.
    /// </summary>
    [Tooltip("Localization key for the label text displayed in the interface.")]
    public LocalizedString labelText;

    /// <summary>
    /// Reference to the Unity Input System <see cref="InputActionReference"/> being rebound.
    /// </summary>
    public InputActionReference inputAction;

    /// <summary>
    /// Index of the keyboard/mouse binding within the input action's bindings list.
    /// Corresponding gamepad bindings are resolved automatically from the same action.
    /// </summary>
    [Tooltip("Keyboard/Mouse binding index inside the input action.")]
    public int bindingIndex;
}

#endregion

/// <summary>
/// Manages the dynamic key/button rebinding interface, automatically switching displayed bindings
/// between Keyboard/Mouse and Gamepad based on <see cref="InputDeviceTracker"/> (Hades-style single-column UX).
/// Handles interactive rebinding, device-scoped conflict resolution, localization, and persistent storage via <see cref="PlayerPrefs"/>.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class RebindManager : MonoBehaviour
{
    #region Constants & Fields

    /// <summary>
    /// Gets whether any <see cref="RebindManager"/> is currently listening for a key/button press.
    /// Used by menu managers to avoid triggering Back/Tab shortcuts while rebinding.
    /// </summary>
    public static bool IsAnyRebindActive { get; private set; }

    /// <summary>
    /// <see cref="PlayerPrefs"/> key used to save JSON serialized input binding overrides.
    /// </summary>
    private const string SaveKey = "ControlBindingsSaved";

    /// <summary>
    /// Input Action Asset containing action maps and default key/gamepad bindings.
    /// </summary>
    [Header("Key Configuration")]
    [SerializeField] private InputActionAsset inputAsset;

    /// <summary>
    /// Array of action rebind setups exposed in the inspector for configuration.
    /// </summary>
    [SerializeField] private ActionRebindSetup[] actionsToRebind;

    /// <summary>
    /// Name of the UI Toolkit ScrollView element in UXML where rebind rows are generated.
    /// </summary>
    [Header("UI Elements")]
    [SerializeField] private string scrollViewName = "ControlsScrollView";

    /// <summary>
    /// Name of the UI Toolkit Button element in UXML used to restore default bindings.
    /// </summary>
    [SerializeField] private string restoreButtonName = "BtnRestoreControls";

    private UIDocument uiDocument;
    private ScrollView controlsScrollView;
    private Button restoreDefaultsButton;
    private InputActionRebindingExtensions.RebindingOperation currentRebindOperation;

    /// <summary>
    /// Tracks active UI buttons paired with their setup so labels can update in place on device switches without losing focus.
    /// </summary>
    private readonly List<(Button button, ActionRebindSetup setup)> spawnedRows = new();

    #endregion

    #region Unity Lifecycle

    /// <summary>
    /// Initializes component references.
    /// </summary>
    private void Awake()
    {
        uiDocument = GetComponent<UIDocument>();
    }

    /// <summary>
    /// Caches UI elements, registers event callbacks, loads stored bindings from <see cref="PlayerPrefs"/>,
    /// subscribes to <see cref="InputDeviceTracker"/> and <see cref="LocalizationSettings"/> events, and builds rows.
    /// </summary>
    private void OnEnable()
    {
        if (uiDocument == null) return;

        VisualElement root = uiDocument.rootVisualElement;
        controlsScrollView = root.Q<ScrollView>(scrollViewName);
        restoreDefaultsButton = root.Q<Button>(restoreButtonName);

        RegisterCallbacks();
        LoadBindings();

        if (LocalizationSettings.InitializationOperation.IsDone)
        {
            DrawUI();
        }
        else
        {
            LocalizationSettings.InitializationOperation.Completed += OnLocalizationInitialized;
        }

        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    /// <summary>
    /// Unregisters callbacks, unsubscribes from device and localization events, and disposes any active rebinding operation.
    /// </summary>
    private void OnDisable()
    {
        UnregisterCallbacks();

        LocalizationSettings.InitializationOperation.Completed -= OnLocalizationInitialized;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;

        CancelAndDisposeActiveRebind();
    }

    /// <summary>
    /// Allows pressing Escape on keyboard to cancel an active gamepad rebind operation as a universal fallback.
    /// </summary>
    private void Update()
    {
        if (currentRebindOperation != null &&
            Keyboard.current != null &&
            Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            currentRebindOperation.Cancel();
        }
    }

    #endregion

    #region Callbacks & Event Registration

    /// <summary>
    /// Registers UI button and <see cref="InputDeviceTracker"/> listeners.
    /// </summary>
    private void RegisterCallbacks()
    {
        if (restoreDefaultsButton != null)
            restoreDefaultsButton.clicked += RestoreDefaults;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.OnDeviceChanged += OnInputDeviceChanged;
    }

    /// <summary>
    /// Unregisters UI button and <see cref="InputDeviceTracker"/> listeners.
    /// </summary>
    private void UnregisterCallbacks()
    {
        if (restoreDefaultsButton != null)
            restoreDefaultsButton.clicked -= RestoreDefaults;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.OnDeviceChanged -= OnInputDeviceChanged;
    }

    /// <summary>
    /// Builds the UI once Unity Localization finishes initializing.
    /// </summary>
    private void OnLocalizationInitialized(AsyncOperationHandle<LocalizationSettings> _) => DrawUI();

    /// <summary>
    /// Triggers UI redraw when the selected localization locale changes.
    /// </summary>
    private void OnLocaleChanged(Locale _) => DrawUI();

    /// <summary>
    /// Updates all binding button texts in place when the player switches between Keyboard/Mouse and Gamepad,
    /// preserving UI focus during controller navigation.
    /// </summary>
    private void OnInputDeviceChanged(InputDeviceType _)
    {
        if (currentRebindOperation != null) return;
        RefreshAllButtonTexts();
    }

    #endregion

    #region UI Generation

    /// <summary>
    /// Clears and populates the controls ScrollView with action rebind rows.
    /// </summary>
    private void DrawUI()
    {
        if (controlsScrollView == null || actionsToRebind == null) return;

        controlsScrollView.Clear();
        spawnedRows.Clear();

        foreach (ActionRebindSetup setup in actionsToRebind)
        {
            if (setup.inputAction == null || setup.inputAction.action == null) continue;

            controlsScrollView.Add(CreateRow(setup));
        }
    }

    /// <summary>
    /// Creates a UI row containing a localized action label and a dynamic rebind button.
    /// </summary>
    private VisualElement CreateRow(ActionRebindSetup setup)
    {
        VisualElement row = new();
        row.style.flexDirection = FlexDirection.Row;
        row.style.justifyContent = Justify.Center;
        row.style.alignItems = Align.Center;
        row.style.marginBottom = 8;
        row.style.width = Length.Percent(100);

        Label label = new();
        label.style.color = Color.white;
        label.style.fontSize = 20;
        label.style.width = 300;
        label.style.unityTextAlign = TextAnchor.MiddleLeft;

        var loadOp = setup.labelText.GetLocalizedStringAsync();
        if (loadOp.IsDone)
        {
            label.text = loadOp.Result;
        }
        else
        {
            loadOp.Completed += op => label.text = op.Result;
        }

        Button button = new();
        button.AddToClassList("menu-button");
        button.style.width = 220;
        button.style.height = 42;
        button.style.marginBottom = 0;

        UpdateButtonText(button, setup, GetActiveDevice());
        button.clicked += () => StartRebind(setup, button);

        spawnedRows.Add((button, setup));

        row.Add(label);
        row.Add(button);

        return row;
    }

    /// <summary>
    /// Refreshes the binding labels of all currently spawned buttons for the active input device without rebuilding the DOM.
    /// </summary>
    private void RefreshAllButtonTexts()
    {
        InputDeviceType activeDevice = GetActiveDevice();
        for (int i = 0; i < spawnedRows.Count; i++)
        {
            var entry = spawnedRows[i];
            if (entry.button != null)
            {
                UpdateButtonText(entry.button, entry.setup, activeDevice);
            }
        }
    }

    #endregion

    #region Device & Binding Resolution

    /// <summary>
    /// Returns the currently active input device family from <see cref="InputDeviceTracker"/>, defaulting to Keyboard/Mouse.
    /// </summary>
    private static InputDeviceType GetActiveDevice()
    {
        return InputDeviceTracker.Instance != null
            ? InputDeviceTracker.Instance.CurrentDevice
            : InputDeviceType.KeyboardMouse;
    }

    /// <summary>
    /// Resolves the binding index on <paramref name="action"/> corresponding to the requested <paramref name="device"/>.
    /// Uses <paramref name="keyboardBindingIndex"/> directly for Keyboard/Mouse, and automatically matches the
    /// corresponding Gamepad binding (including composite parts such as D-Pad negative/positive) for Gamepad mode.
    /// </summary>
    private static int ResolveBindingIndex(InputAction action, int keyboardBindingIndex, InputDeviceType device)
    {
        if (action == null || keyboardBindingIndex < 0 || keyboardBindingIndex >= action.bindings.Count)
            return -1;

        if (device == InputDeviceType.KeyboardMouse)
            return keyboardBindingIndex;

        InputBinding referenceBinding = action.bindings[keyboardBindingIndex];

        if (referenceBinding.isPartOfComposite)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding candidate = action.bindings[i];
                if (candidate.isPartOfComposite &&
                    string.Equals(candidate.name, referenceBinding.name, StringComparison.OrdinalIgnoreCase) &&
                    IsGamepadBinding(candidate))
                {
                    return i;
                }
            }
            return -1;
        }

        for (int i = 0; i < action.bindings.Count; i++)
        {
            InputBinding candidate = action.bindings[i];
            if (!candidate.isComposite && !candidate.isPartOfComposite && IsGamepadBinding(candidate))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// Determines whether an <see cref="InputBinding"/> belongs to the Gamepad control scheme.
    /// Checks both binding groups and default path so unbound overrides ("") remain identifiable.
    /// </summary>
    private static bool IsGamepadBinding(InputBinding binding)
    {
        if (!string.IsNullOrEmpty(binding.groups) &&
            binding.groups.IndexOf("Gamepad", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return true;
        }

        if (!string.IsNullOrEmpty(binding.path) &&
            binding.path.StartsWith("<Gamepad>", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    #endregion

    #region Rebinding Logic

    /// <summary>
    /// Initiates an interactive rebinding operation restricted to the currently active device family.
    /// Excludes analog sticks on Gamepad so only D-Pad and buttons can be bound.
    /// </summary>
    private void StartRebind(ActionRebindSetup setup, Button button)
    {
        if (currentRebindOperation != null) return;

        InputAction action = setup.inputAction != null ? setup.inputAction.action : null;
        if (action == null) return;

        InputDeviceType targetDevice = GetActiveDevice();
        int targetBindingIndex = ResolveBindingIndex(action, setup.bindingIndex, targetDevice);
        if (targetBindingIndex < 0) return;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.IsSwitchingLocked = true;
        IsAnyRebindActive = true;

        action.Disable();

        button.text = "[ ... ]";
        button.Blur();

        var rebind = action
            .PerformInteractiveRebinding(targetBindingIndex)
            .OnMatchWaitForAnother(0.1f);

        if (targetDevice == InputDeviceType.Gamepad)
        {
            rebind
                .WithControlsHavingToMatchPath("<Gamepad>")
                .WithControlsExcluding("<Gamepad>/leftStick")
                .WithControlsExcluding("<Gamepad>/rightStick")
                .WithControlsExcluding("<Gamepad>/start")
                .WithCancelingThrough("<Gamepad>/start");
        }
        else
        {
            rebind
                .WithControlsExcluding("<Gamepad>")
                .WithControlsExcluding("<Joystick>")
                .WithControlsExcluding("<XRController>")
                .WithControlsExcluding("<Touchscreen>")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithControlsExcluding("<Mouse>/scroll")
                .WithCancelingThrough("<Keyboard>/escape");
        }

        currentRebindOperation = rebind
            .OnComplete(op => OnRebindComplete(op, setup, targetBindingIndex, targetDevice))
            .OnCancel(op => OnRebindCanceled(op, setup, button, targetDevice))
            .Start();
    }

    /// <summary>
    /// Completes the rebind operation, resolves conflicts within the same device family, saves overrides, and refreshes labels.
    /// </summary>
    private void OnRebindComplete(
        InputActionRebindingExtensions.RebindingOperation operation,
        ActionRebindSetup setup,
        int targetBindingIndex,
        InputDeviceType targetDevice)
    {
        operation.Dispose();
        currentRebindOperation = null;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.IsSwitchingLocked = false;
        IsAnyRebindActive = false;

        InputAction action = setup.inputAction.action;
        if (action == null) return;

        string newPath = action.bindings[targetBindingIndex].effectivePath;
        ResolveConflicts(setup, targetBindingIndex, targetDevice, newPath);

        action.Enable();
        SaveBindings();
        RefreshAllButtonTexts();
    }

    /// <summary>
    /// Unbinds any other action slot within the same device family that already uses <paramref name="newPath"/>.
    /// </summary>
    private void ResolveConflicts(
        ActionRebindSetup changedSetup,
        int changedBindingIndex,
        InputDeviceType device,
        string newPath)
    {
        if (string.IsNullOrEmpty(newPath)) return;

        foreach (ActionRebindSetup otherSetup in actionsToRebind)
        {
            InputAction otherAction = otherSetup.inputAction != null ? otherSetup.inputAction.action : null;
            if (otherAction == null) continue;

            int otherIndex = ResolveBindingIndex(otherAction, otherSetup.bindingIndex, device);
            if (otherIndex < 0 || otherIndex >= otherAction.bindings.Count) continue;

            bool isSameSlot = otherAction == changedSetup.inputAction.action && otherIndex == changedBindingIndex;
            if (isSameSlot) continue;

            InputBinding otherBinding = otherAction.bindings[otherIndex];
            string currentPath = otherBinding.hasOverrides ? otherBinding.overridePath : otherBinding.path;

            if (PathsMatch(currentPath, newPath))
            {
                otherAction.ApplyBindingOverride(otherIndex, string.Empty);
            }
        }
    }

    /// <summary>
    /// Compares two Input System control paths in a layout-agnostic way (e.g. "&lt;Keyboard&gt;/d" vs "/Keyboard/d").
    /// </summary>
    private static bool PathsMatch(string pathA, string pathB)
    {
        if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB)) return false;
        if (string.Equals(pathA, pathB, StringComparison.OrdinalIgnoreCase)) return true;

        bool isMouseA = pathA.IndexOf("Mouse", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isMouseB = pathB.IndexOf("Mouse", StringComparison.OrdinalIgnoreCase) >= 0;
        if (isMouseA != isMouseB) return false;

        string normA = NormalizeControlPath(pathA);
        string normB = NormalizeControlPath(pathB);
        return string.Equals(normA, normB, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Normalizes device path syntax so runtime override paths (e.g. "&lt;XInputControllerWindows&gt;/buttonSouth")
    /// match generic layout paths (e.g. "&lt;Gamepad&gt;/buttonSouth").
    /// </summary>
    private static string NormalizeControlPath(string path)
    {
        string trimmed = path.Trim().TrimStart('/');
        int slashIdx = trimmed.IndexOf('/');
        return slashIdx >= 0 ? trimmed.Substring(slashIdx + 1) : trimmed;
    }

    /// <summary>
    /// Handles cancellation of an interactive rebind operation, unlocking device tracking and restoring button text.
    /// </summary>
    private void OnRebindCanceled(
        InputActionRebindingExtensions.RebindingOperation operation,
        ActionRebindSetup setup,
        Button button,
        InputDeviceType targetDevice)
    {
        operation.Dispose();
        currentRebindOperation = null;

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.IsSwitchingLocked = false;
        IsAnyRebindActive = false;

        setup.inputAction.action?.Enable();
        UpdateButtonText(button, setup, targetDevice);
    }

    /// <summary>
    /// Safely cancels and disposes any active rebind operation when leaving the menu.
    /// </summary>
    private void CancelAndDisposeActiveRebind()
    {
        if (currentRebindOperation != null)
        {
            currentRebindOperation.Cancel();
            currentRebindOperation?.Dispose();
            currentRebindOperation = null;
        }

        if (InputDeviceTracker.Instance != null)
            InputDeviceTracker.Instance.IsSwitchingLocked = false;
        IsAnyRebindActive = false;
    }

    /// <summary>
    /// Updates a row button's text with the human-readable control name for the specified device family.
    /// Uses connected gamepad metadata (e.g. Xbox A/B/X/Y or PlayStation symbols/names) when available.
    /// </summary>
    private void UpdateButtonText(Button button, ActionRebindSetup setup, InputDeviceType device)
    {
        InputAction action = setup.inputAction != null ? setup.inputAction.action : null;
        if (action == null) return;

        int bindingIndex = ResolveBindingIndex(action, setup.bindingIndex, device);
        if (bindingIndex < 0 || bindingIndex >= action.bindings.Count)
        {
            button.text = "---";
            return;
        }

        InputBinding binding = action.bindings[bindingIndex];
        string path = binding.hasOverrides ? binding.overridePath : binding.path;

        if (string.IsNullOrEmpty(path))
        {
            button.text = "---";
            return;
        }

        if (device == InputDeviceType.Gamepad && Gamepad.current != null)
        {
            InputControl control = InputControlPath.TryFindControl(Gamepad.current, path);
            if (control != null)
            {
                string display = !string.IsNullOrWhiteSpace(control.shortDisplayName)
                    ? control.shortDisplayName
                    : control.displayName;
                if (!string.IsNullOrWhiteSpace(display))
                {
                    button.text = display;
                    return;
                }
            }
        }

        button.text = InputControlPath.ToHumanReadableString(
            path,
            InputControlPath.HumanReadableStringOptions.OmitDevice);
    }

    #endregion

    #region Save / Load / Restore

    /// <summary>
    /// Saves current binding overrides from <see cref="InputActionAsset"/> to <see cref="PlayerPrefs"/> as JSON.
    /// </summary>
    private void SaveBindings()
    {
        if (inputAsset == null) return;
        PlayerPrefs.SetString(SaveKey, inputAsset.SaveBindingOverridesAsJson());
        PlayerPrefs.Save();
    }

    /// <summary>
    /// Loads binding overrides from <see cref="PlayerPrefs"/> JSON data into <see cref="InputActionAsset"/>.
    /// </summary>
    private void LoadBindings()
    {
        if (inputAsset == null) return;
        string json = PlayerPrefs.GetString(SaveKey, string.Empty);
        if (!string.IsNullOrEmpty(json))
            inputAsset.LoadBindingOverridesFromJson(json);
    }

    /// <summary>
    /// Cancels any active rebind operation, restores default bindings for the currently active device family
    /// (preserving custom bindings on the other device), persists overrides, and refreshes UI labels.
    /// </summary>
    private void RestoreDefaults()
    {
        CancelAndDisposeActiveRebind();

        if (actionsToRebind != null)
        {
            InputDeviceType activeDevice = GetActiveDevice();
            foreach (ActionRebindSetup setup in actionsToRebind)
            {
                InputAction action = setup.inputAction != null ? setup.inputAction.action : null;
                if (action == null) continue;

                int idx = ResolveBindingIndex(action, setup.bindingIndex, activeDevice);
                if (idx >= 0 && idx < action.bindings.Count)
                {
                    action.RemoveBindingOverride(idx);
                }
            }

            SaveBindings();
        }

        RefreshAllButtonTexts();
    }

    #endregion
}
