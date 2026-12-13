using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

namespace IronfallGodot.Core;

public class SettingsData
{
    public float MasterVolume { get; set; } = 0.85f;
    public float MusicVolume { get; set; } = 0.45f;
    public float SfxVolume { get; set; } = 0.90f;
    public float AmbientVolume { get; set; } = 0.70f;

    public string GraphicsPreset { get; set; } = "high";
    public int DrawDistance { get; set; } = 520;
    public float Fov { get; set; } = 75f;
    public string DisplayMode { get; set; } = "windowed";
    public int Width { get; set; } = 1600;
    public int Height { get; set; } = 900;
    public bool VSync { get; set; } = true;
    public int ShadowQuality { get; set; } = 2; // 0 off, 1 low, 2 high
    public int Msaa { get; set; } = 2; // 0 off, 1 2x, 2 4x
    public int GrassDensity { get; set; } = 2; // 0 off, 1 low, 2 high

    public float MouseSensitivity { get; set; } = 0.0022f;
    public float AdsSensitivityMult { get; set; } = 0.68f;
    public bool InvertY { get; set; } = false;

    public string CrosshairShape { get; set; } = "cross_dot";
    public string CrosshairColor { get; set; } = "#e2e8f0";
    public float CrosshairSize { get; set; } = 10f;
    public bool ShowFps { get; set; } = true;
    public string Language { get; set; } = "ru";
    public string PlayerName { get; set; } = "Выживший";
    public string HairStyle { get; set; } = "default";
    public string SelectedServerId { get; set; } = "official_eu_2x";
    public Dictionary<string, string> KeyBindings { get; set; } = new();
}

public partial class GameConfig : Node
{
    public static GameConfig Instance { get; private set; } = null!;
    public SettingsData Current { get; private set; } = new();

    private const string SettingsPath = "user://settings.json";

    public override void _EnterTree()
    {
        Instance = this;
        Load();
        EnsureInputMap();
        Apply();
    }

    public void Load()
    {
        if (FileAccess.FileExists(SettingsPath))
        {
            try
            {
                using var f = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Read);
                if (f != null)
                {
                    var parsed = JsonSerializer.Deserialize<SettingsData>(f.GetAsText());
                    if (parsed != null) Current = parsed;
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[GameConfig] Failed reading settings: {ex.Message}");
            }
        }
        if (Current.KeyBindings.Count == 0)
            InitDefaultKeyBindings();
    }

    public void Save()
    {
        using var f = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Write);
        f?.StoreString(JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void InitDefaultKeyBindings()
    {
        Current.KeyBindings = new Dictionary<string, string>
        {
            ["move_forward"] = "W",
            ["move_backward"] = "S",
            ["move_left"] = "A",
            ["move_right"] = "D",
            ["jump"] = "Space",
            ["sprint"] = "Shift",
            ["crouch"] = "Ctrl",
            ["reload"] = "R",
            ["interact"] = "E",
            ["inventory"] = "Tab",
            ["crafting"] = "Q",
            ["map"] = "G",
            ["freelook"] = "Alt",
            ["third_person"] = "V",
            ["flashlight"] = "F",
            ["chat"] = "Enter",
            ["console"] = "F1",
            ["tech_tree"] = "T",
            ["social"] = "U",
            ["rotate_piece"] = "R",
        };
    }

    public void EnsureInputMap()
    {
        var defaults = new Dictionary<string, Key>
        {
            ["move_forward"] = Key.W,
            ["move_backward"] = Key.S,
            ["move_left"] = Key.A,
            ["move_right"] = Key.D,
            ["jump"] = Key.Space,
            ["sprint"] = Key.Shift,
            ["crouch"] = Key.Ctrl,
            ["reload"] = Key.R,
            ["interact"] = Key.E,
            ["inventory"] = Key.Tab,
            ["crafting"] = Key.Q,
            ["map"] = Key.G,
            ["freelook"] = Key.Alt,
            ["third_person"] = Key.V,
            ["flashlight"] = Key.F,
            ["chat"] = Key.Enter,
            ["console"] = Key.F1,
            ["tech_tree"] = Key.T,
            ["social"] = Key.U,
            ["rotate_piece"] = Key.R,
            ["hotbar_1"] = Key.Key1,
            ["hotbar_2"] = Key.Key2,
            ["hotbar_3"] = Key.Key3,
            ["hotbar_4"] = Key.Key4,
            ["hotbar_5"] = Key.Key5,
            ["hotbar_6"] = Key.Key6,
        };

        foreach (var kv in defaults)
        {
            if (!InputMap.HasAction(kv.Key)) InputMap.AddAction(kv.Key);
            if (InputMap.ActionGetEvents(kv.Key).Count == 0)
            {
                Key code = kv.Value;
                if (Current.KeyBindings.TryGetValue(kv.Key, out var boundStr))
                {
                    var parsed = OS.FindKeycodeFromString(boundStr);
                    if (parsed != Key.None) code = parsed;
                }
                InputMap.ActionAddEvent(kv.Key, new InputEventKey { PhysicalKeycode = code });
            }
        }

        // Mouse actions
        EnsureMouseAction("fire", MouseButton.Left);
        EnsureMouseAction("aim", MouseButton.Right);
    }

    private static void EnsureMouseAction(string action, MouseButton btn)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        if (InputMap.ActionGetEvents(action).Count == 0)
            InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = btn });
    }

    public void RebindKey(string action, Key newKey)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        InputMap.ActionEraseEvents(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = newKey });
        Current.KeyBindings[action] = OS.GetKeycodeString(newKey);
        Save();
    }

    public void Apply()
    {
        SetBusLinear("Master", Current.MasterVolume);
        SetBusLinear("Music", Current.MusicVolume);
        SetBusLinear("SFX", Current.SfxVolume);
        SetBusLinear("Ambient", Current.AmbientVolume);

        DisplayServer.WindowSetVsyncMode(Current.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        var mode = Current.DisplayMode switch
        {
            "fullscreen" => DisplayServer.WindowMode.Fullscreen,
            "borderless" => DisplayServer.WindowMode.ExclusiveFullscreen,
            _ => DisplayServer.WindowMode.Windowed,
        };
        if (DisplayServer.WindowGetMode() != mode)
            DisplayServer.WindowSetMode(mode);

        if (mode == DisplayServer.WindowMode.Windowed)
            DisplayServer.WindowSetSize(new Vector2I(Current.Width, Current.Height));

        var vp = GetViewport();
        if (vp != null)
        {
            vp.Msaa3D = Current.Msaa switch
            {
                2 => (Viewport.Msaa)2,
                1 => (Viewport.Msaa)1,
                _ => Viewport.Msaa.Disabled,
            };
        }
    }

    private static void SetBusLinear(string busName, float linear)
    {
        int idx = AudioServer.GetBusIndex(busName);
        if (idx < 0) return;
        float clamped = Math.Clamp(linear, 0.0001f, 1.5f);
        AudioServer.SetBusVolumeDb(idx, Mathf.LinearToDb(clamped));
    }
}
