using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using System.Collections.Generic;

[BepInPlugin("danielrbz.CustomKeybinds", "Custom Keybinds", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    private InputActionAsset actions;
    private Dictionary<string, ConfigEntry<string>> keybindConfigs = new();
    private List<string> actionNames = new();
    private ConfigEntry<string> possibleActions;
    private ConfigEntry<string> acceptableKeys;

    // ui state
    private bool showUI = false;
    private string listeningFor = null;
    private Vector2 scrollPos = Vector2.zero;

    // only keep these actions (hotbar actions removed)
    private static readonly HashSet<string> allowedActions = new()
    {
        "Interact",
        "Drop",
        "UsePrimary",
        "UseSecondary",
        "Jump",
        "Sprint",
        "Crouch",
        "Emote",
        "Ping",
        "PushToTalk"
    };

    // mouse button names for inputsystem
    private static readonly string[] mouseButtons = new[]
    {
        "leftButton", "rightButton", "middleButton",
        "backButton", "forwardButton", "press"
    };

    // display names for ui
    private static readonly Dictionary<string, string> mouseDisplayNames = new()
    {
        { "leftButton", "Mouse1" },
        { "rightButton", "Mouse2" },
        { "middleButton", "Mouse3" },
        { "backButton", "Mouse4" },
        { "forwardButton", "Mouse5" },
        { "press", "MousePress" }
    };

    private void Awake()
    {
        Logger.LogInfo("Plugin Custom Keybinds is loaded!");

        actions = Resources.FindObjectsOfTypeAll<InputActionAsset>()[0];

        // gather only allowed action names
        actionNames.Clear();
        foreach (var action in actions)
        {
            if (allowedActions.Contains(action.name) && !actionNames.Contains(action.name))
                actionNames.Add(action.name);
        }

        // only set possibleactions once
        possibleActions = Config.Bind("Help", "PossibleActions", string.Join(", ", actionNames), "List of all possible action names (read-only).");

        // only set acceptablekeys once
        var allKeys = string.Join(", ", System.Enum.GetNames(typeof(Key)));
        var allMouse = string.Join(", ", mouseDisplayNames.Values);
        acceptableKeys = Config.Bind("Help", "AcceptableKeys", allKeys + ", " + allMouse, "List of all acceptable key/mouse names for keybinds (read-only).");

        // create config entries for each allowed action
        foreach (var name in actionNames)
        {
            string defaultBind = "";

            // use first keyboard/mouse binding for each action
            var action = actions.FindAction(name, true);
            if (action != null)
            {
                foreach (var binding in action.bindings)
                {
                    if (binding.effectivePath != null)
                    {
                        if (binding.effectivePath.StartsWith("<Keyboard>/"))
                        {
                            var keyName = binding.effectivePath.Substring("<Keyboard>/".Length);
                            if (keyName.StartsWith("digit") && keyName.Length == 6)
                            {
                                int digit = keyName[5] - '0';
                                if (digit >= 0 && digit <= 9)
                                    keyName = $"Digit{digit}";
                            }
                            defaultBind = keyName;
                            Logger.LogInfo($"Default for {name}: {defaultBind} from binding {binding.effectivePath}");
                            break;
                        }
                        else if (binding.effectivePath.StartsWith("<Mouse>/"))
                        {
                            var mouseName = binding.effectivePath.Substring("<Mouse>/".Length);
                            defaultBind = mouseDisplayNames.ContainsKey(mouseName) ? mouseDisplayNames[mouseName] : mouseName;
                            Logger.LogInfo($"Default for {name}: {defaultBind} from binding {binding.effectivePath}");
                            break;
                        }
                    }
                }
            }

            Logger.LogInfo($"Config default for {name}: {defaultBind}");
            var entry = Config.Bind("Keybinds", $"{name}Bind", defaultBind, $"Key or mouse button to bind {name}");
            keybindConfigs[name] = entry;

            // apply initial rebind
            if (!string.IsNullOrEmpty(entry.Value))
                ApplyRebind(name, entry.Value);
        }
    }

    private void Update()
    {
        // toggle ui with f10
        if (Keyboard.current.f10Key.wasPressedThisFrame)
            showUI = !showUI;

        // if listening for a new key, capture it
        if (listeningFor != null)
        {
            // remove bind if escape is pressed
            if (Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                keybindConfigs[listeningFor].Value = "";
                RemoveRebind(listeningFor);
                Logger.LogInfo($"Removed keybind for {listeningFor}");
                listeningFor = null;
                return;
            }

            // keyboard keys
            foreach (KeyControl key in Keyboard.current.allKeys)
            {
                if (key.wasPressedThisFrame)
                {
                    // prevent duplicate keybinds
                    foreach (var kvp in keybindConfigs)
                    {
                        if (kvp.Key != listeningFor && kvp.Value.Value == key.keyCode.ToString() && !string.IsNullOrEmpty(kvp.Value.Value))
                        {
                            Logger.LogWarning($"Key {key.keyCode} is already bound to {kvp.Key}. Unbind it first.");
                            listeningFor = null;
                            return;
                        }
                    }

                    Logger.LogInfo($"Rebinding {listeningFor} to {key.keyCode}");
                    keybindConfigs[listeningFor].Value = key.keyCode.ToString();
                    ApplyRebind(listeningFor, key.keyCode.ToString());
                    listeningFor = null;
                    break;
                }
            }

            // mouse buttons
            for (int i = 0; i < mouseButtons.Length; i++)
            {
                var mouseControl = GetMouseControl(mouseButtons[i]);
                if (mouseControl != null && mouseControl.wasPressedThisFrame)
                {
                    string mouseBindName = mouseDisplayNames.ContainsKey(mouseButtons[i]) ? mouseDisplayNames[mouseButtons[i]] : mouseButtons[i];

                    // prevent duplicate mouse binds
                    foreach (var kvp in keybindConfigs)
                    {
                        if (kvp.Key != listeningFor && kvp.Value.Value == mouseBindName && !string.IsNullOrEmpty(kvp.Value.Value))
                        {
                            Logger.LogWarning($"Mouse button {mouseBindName} is already bound to {kvp.Key}. Unbind it first.");
                            listeningFor = null;
                            return;
                        }
                    }

                    Logger.LogInfo($"Rebinding {listeningFor} to {mouseBindName}");
                    keybindConfigs[listeningFor].Value = mouseBindName;
                    ApplyRebind(listeningFor, mouseBindName);
                    listeningFor = null;
                    break;
                }
            }
        }
    }

    private ButtonControl GetMouseControl(string buttonName)
    {
        return buttonName switch
        {
            "leftButton" => Mouse.current.leftButton,
            "rightButton" => Mouse.current.rightButton,
            "middleButton" => Mouse.current.middleButton,
            "backButton" => Mouse.current.backButton,
            "forwardButton" => Mouse.current.forwardButton,
            "press" => Mouse.current.press,
            _ => null
        };
    }

    private void OnGUI()
    {
        if (!showUI) return;

        GUILayout.BeginArea(new Rect(20, 20, 400, 650), "Keybinds", GUI.skin.window);

        GUILayout.Label("Change any keybind below:");

        // scrollable area for all keybinds
        scrollPos = GUILayout.BeginScrollView(scrollPos, GUILayout.Width(380), GUILayout.Height(550));
        foreach (var name in actionNames)
        {
            string display = keybindConfigs[name].Value;
            if (mouseDisplayNames.ContainsValue(display))
                display = display; // already user-friendly
            else if (System.Enum.TryParse<Key>(display, out var key))
            {
                // show "1" for digit1, etc.
                if (key >= Key.Digit0 && key <= Key.Digit9)
                    display = ((int)key - (int)Key.Digit0).ToString();
                else
                    display = key.ToString();
            }
            else if (string.IsNullOrEmpty(display))
                display = "None";

            GUILayout.BeginHorizontal();
            GUILayout.Label($"{name}: {display}", GUILayout.Width(250));
            if (GUILayout.Button("Change", GUILayout.Width(100)))
                listeningFor = name;
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();

        GUILayout.Space(10);
        GUILayout.Label("Press F10 to toggle this menu.");

        GUILayout.EndArea();

        if (listeningFor != null)
        {
            GUI.Label(new Rect(20, 680, 400, 30), $"Press a key or mouse button to rebind {listeningFor}... (Escape to remove)");
        }
    }

    private void ApplyRebind(string actionName, string newBind)
    {
        var action = actions.FindAction(actionName, true);
        if (action != null)
        {
            string path = null;
            if (System.Enum.TryParse<Key>(newBind, out var key))
            {
                string keyPath = key.ToString().ToLower();
                // Fix for number keys: convert DigitN to digitN
                if (key >= Key.Digit0 && key <= Key.Digit9)
                    keyPath = $"digit{(int)key - (int)Key.Digit0}";
                path = $"<Keyboard>/{keyPath}";
            }
            else if (mouseDisplayNames.ContainsValue(newBind))
            {
                // Find the internal mouse button name
                string mouseButton = null;
                foreach (var kvp in mouseDisplayNames)
                {
                    if (kvp.Value == newBind)
                    {
                        mouseButton = kvp.Key;
                        break;
                    }
                }
                if (mouseButton != null)
                    path = $"<Mouse>/{mouseButton}";
            }

            Logger.LogInfo($"Trying to rebind {actionName} to {path} (from {newBind})");

            if (!string.IsNullOrEmpty(path))
            {
                action.ApplyBindingOverride(path);
                Logger.LogInfo($"Rebound {actionName} to {path}");
            }
            else
            {
                Logger.LogWarning($"Invalid bind: {newBind}");
            }
        }
        else
        {
            Logger.LogWarning($"Could not find action: {actionName}");
        }
    }

    private void RemoveRebind(string actionName)
    {
        var action = actions.FindAction(actionName, true);
        if (action != null)
        {
            action.ApplyBindingOverride(string.Empty); // Removes override
            Logger.LogInfo($"Removed binding override for {actionName}");
        }
    }
}