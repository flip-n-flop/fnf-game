using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Serialization;

/// <summary>
/// Identifies the active input device family last used by the player.
/// </summary>
public enum InputDeviceType
{
    KeyboardMouse,
    Gamepad
}

/// <summary>
/// Tracks which input device family (keyboard/mouse vs gamepad) the player last interacted with.
/// Automatically bootstraps before the first scene loads, persists across scene transitions,
/// and notifies listeners such as <see cref="RebindManager"/> and tutorial prompts whenever the active device changes.
/// </summary>
public class InputDeviceTracker : MonoBehaviour
{
    #region Properties & Events

    /// <summary>
    /// Singleton instance persisted across scenes.
    /// </summary>
    public static InputDeviceTracker Instance { get; private set; }

    /// <summary>
    /// Gets the input device family most recently used by the player.
    /// </summary>
    public InputDeviceType CurrentDevice { get; private set; } = InputDeviceType.KeyboardMouse;

    /// <summary>
    /// Gets or sets whether device switching is temporarily locked (e.g. during an interactive key rebind).
    /// </summary>
    public bool IsSwitchingLocked { get; set; }

    /// <summary>
    /// Fired immediately whenever <see cref="CurrentDevice"/> changes.
    /// </summary>
    public event Action<InputDeviceType> OnDeviceChanged;

    #endregion

    #region Serialized Fields

    /// <summary>
    /// Minimum analog stick magnitude required to count as intentional gamepad input (ignores stick drift).
    /// </summary>
    [Tooltip("Minimum analog stick magnitude required to register as gamepad input (ignores stick drift).")]
    [FormerlySerializedAs("deadZoneAnalogico")]
    [SerializeField] private float analogDeadzone = 0.3f;

    /// <summary>
    /// Minimum mouse cursor delta (in pixels per frame) required to count as intentional mouse movement.
    /// </summary>
    [Tooltip("Minimum mouse movement delta in pixels to switch back to Keyboard/Mouse.")]
    [SerializeField] private float mouseMoveThreshold = 4f;

    #endregion

    #region Bootstrap & Unity Lifecycle

    /// <summary>
    /// Ensures an <see cref="InputDeviceTracker"/> instance exists automatically in every scene (including main menu).
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;

        GameObject go = new GameObject(nameof(InputDeviceTracker));
        go.AddComponent<InputDeviceTracker>();
    }

    /// <summary>
    /// Enforces singleton uniqueness and marks the tracker object as persistent across scenes.
    /// </summary>
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>
    /// Clears the singleton reference if this instance is destroyed.
    /// </summary>
    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Polls active input devices each frame to detect device family switches.
    /// </summary>
    private void Update()
    {
        if (IsSwitchingLocked) return;

        if (DetectedGamepadInput())
        {
            SetActiveDevice(InputDeviceType.Gamepad);
        }
        else if (DetectedKeyboardOrMouseInput())
        {
            SetActiveDevice(InputDeviceType.KeyboardMouse);
        }
    }

    #endregion

    #region Detection Helpers

    /// <summary>
    /// Checks whether any keyboard key, mouse button, scroll wheel, or intentional mouse motion occurred this frame.
    /// </summary>
    /// <returns>True if keyboard or mouse activity was detected.</returns>
    private bool DetectedKeyboardOrMouseInput()
    {
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame)
            return true;

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.leftButton.wasPressedThisFrame ||
                mouse.rightButton.wasPressedThisFrame ||
                mouse.middleButton.wasPressedThisFrame)
                return true;

            if (mouse.scroll.ReadValue().sqrMagnitude > 0.01f)
                return true;

            if (mouse.delta.ReadValue().sqrMagnitude > mouseMoveThreshold * mouseMoveThreshold)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether any gamepad button (including D-Pad and triggers) or stick deflection above deadzone occurred this frame.
    /// </summary>
    /// <returns>True if gamepad activity was detected.</returns>
    private bool DetectedGamepadInput()
    {
        Gamepad gamepad = Gamepad.current;
        if (gamepad == null) return false;

        float deadzoneSq = analogDeadzone * analogDeadzone;
        if (gamepad.leftStick.ReadValue().sqrMagnitude > deadzoneSq) return true;
        if (gamepad.rightStick.ReadValue().sqrMagnitude > deadzoneSq) return true;

        var controls = gamepad.allControls;
        for (int i = 0; i < controls.Count; i++)
        {
            if (controls[i] is ButtonControl button && button.wasPressedThisFrame)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Updates <see cref="CurrentDevice"/> and invokes <see cref="OnDeviceChanged"/> when the active device family changes.
    /// </summary>
    /// <param name="newDevice">Newly detected device family.</param>
    private void SetActiveDevice(InputDeviceType newDevice)
    {
        if (newDevice == CurrentDevice) return;

        CurrentDevice = newDevice;
        OnDeviceChanged?.Invoke(newDevice);
    }

    #endregion
}
