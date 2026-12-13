using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Audio;
using IronfallGodot.Building;
using IronfallGodot.Core;
using IronfallGodot.Crafting;
using IronfallGodot.Inventory;
using IronfallGodot.World;

namespace IronfallGodot.UI;

public partial class CrosshairCanvas : Control
{
    public float HitmarkerTimer;
    public bool HitmarkerLethal;

    public override void _Process(double delta)
    {
        if (HitmarkerTimer > 0f)
        {
            HitmarkerTimer = MathF.Max(0f, HitmarkerTimer - (float)delta);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        Vector2 c = Size * 0.5f;
        var cfg = GameConfig.Instance.Current;
        Color col = Color.FromHtml(cfg.CrosshairColor);
        float sz = Math.Clamp(cfg.CrosshairSize, 4f, 24f);

        if (cfg.CrosshairShape == "dot")
        {
            DrawCircle(c, 2.5f, col);
        }
        else if (cfg.CrosshairShape == "circle")
        {
            DrawArc(c, sz * 0.7f, 0f, Mathf.Tau, 24, col, 1.6f);
            DrawCircle(c, 1.5f, col);
        }
        else
        {
            float gap = 3.5f;
            DrawLine(c - new Vector2(sz, 0), c - new Vector2(gap, 0), col, 1.8f);
            DrawLine(c + new Vector2(gap, 0), c + new Vector2(sz, 0), col, 1.8f);
            DrawLine(c - new Vector2(0, sz), c - new Vector2(0, gap), col, 1.8f);
            DrawLine(c + new Vector2(0, gap), c + new Vector2(0, sz), col, 1.8f);
            DrawCircle(c, 1.5f, col);
        }

        if (HitmarkerTimer > 0f)
        {
            Color hc = HitmarkerLethal ? new Color(1f, 0.2f, 0.2f, HitmarkerTimer * 4f) : new Color(1f, 1f, 1f, HitmarkerTimer * 4f);
            float d1 = 5f, d2 = 13f;
            DrawLine(c + new Vector2(-d2, -d2), c + new Vector2(-d1, -d1), hc, 2.2f);
            DrawLine(c + new Vector2(d1, -d1), c + new Vector2(d2, -d2), hc, 2.2f);
            DrawLine(c + new Vector2(-d2, d2), c + new Vector2(-d1, d1), hc, 2.2f);
            DrawLine(c + new Vector2(d1, d1), c + new Vector2(d2, d2), hc, 2.2f);
        }
    }
}

public partial class GameHudAndMenus : CanvasLayer
{
    public event Action? ReturnToMainMenuRequested;

    private WorldSession _session = null!;
    private CrosshairCanvas _crosshair = null!;

    // Always-on HUD elements
    private Label _compassLbl = null!, _poiLbl = null!, _fpsLbl = null!, _weatherLbl = null!;
    private Label _promptLbl = null!, _eventBannerLbl = null!;
    private ProgressBar _hpBar = null!, _hunBar = null!, _thiBar = null!, _radBar = null!, _oxBar = null!, _xpBar = null!;
    private Label _hpVal = null!, _hunVal = null!, _thiVal = null!, _tempVal = null!, _radVal = null!, _lvlVal = null!, _ammoBadge = null!;
    private ColorRect _bleedVignette = null!;
    private VBoxContainer _notifBox = null!, _killfeedBox = null!, _chatLogBox = null!;
    private HBoxContainer _hotbarRow = null!;
    private readonly Button[] _hotbarBtns = new Button[InventorySystem.HotbarSlotsCount];
    private LineEdit _chatInput = null!;
    private Control _chatPanel = null!;

    // Modal panels
    private string? _activePanel; // null, inventory, craft, techtree, map, station, trader, social, build_wheel, hammer_wheel, codelock, pause, console, dead
    private Control _invModal = null!, _craftModal = null!, _techModal = null!, _stationModal = null!;
    private Control _traderModal = null!, _socialModal = null!, _buildModal = null!, _hammerModal = null!;
    private Control _codelockModal = null!, _deathModal = null!, _pauseModal = null!, _consoleModal = null!;
    private WorldMapUI _mapModal = null!;

    // Inventory & Loot state
    private GridContainer _invMainGrid = null!, _invHotbarGrid = null!, _invEquipGrid = null!, _lootGrid = null!;
    private Control _lootSidePanel = null!;
    private Label _lootTitleLbl = null!, _selectedItemTitle = null!, _selectedItemDesc = null!, _equipTotalsLbl = null!;
    private ContainerState? _openContainer;
    private (string Zone, int Idx)? _selectedSlot;

    // Craft / Tech / Station / Trader dynamic lists
    private VBoxContainer _craftListBox = null!, _craftQueueBox = null!, _techListBox = null!, _traderListBox = null!, _socialListBox = null!, _bagRespawnList = null!;
    private LineEdit _craftSearch = null!, _clanNameEdit = null!, _clanTagEdit = null!, _pinInput = null!, _consoleInput = null!;
    private RichTextLabel _consoleLog = null!;
    private string _craftCategory = "all";
    private int _techTierTab = 1;

    private StructureState? _openStation;
    private Label _stationTitleLbl = null!, _stationStatusLbl = null!;
    private HBoxContainer _stationSlotsBox = null!;
    private Button _stationToggleBtn = null!;

    private StructureState? _hammerTarget;
    private StructureState? _codelockTarget;
    private Label _deathCauseLbl = null!, _deathStatsLbl = null!;
    private float _bannerTimer;

    public override void _Ready()
    {
        Layer = 10;
        _session = GetParent<WorldSession>();
        BuildHud();
        BuildModals();
    }

    public void BindToWorldSession()
    {
        SubscribeEvents();
        RefreshHotbar();
        RefreshVitals();
    }

    private static StyleBoxFlat Box(Color bg, Color border, int rad = 4, int bw = 1) => new()
    {
        BgColor = bg, BorderColor = border,
        BorderWidthLeft = bw, BorderWidthRight = bw, BorderWidthTop = bw, BorderWidthBottom = bw,
        CornerRadiusTopLeft = rad, CornerRadiusTopRight = rad, CornerRadiusBottomLeft = rad, CornerRadiusBottomRight = rad,
        ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6,
    };

    private void SubscribeEvents()
    {
        var eb = EventBus.Instance;
        eb.VitalsChanged += RefreshVitals;
        eb.InventoryChanged += () => { RefreshHotbar(); if (_activePanel == "inventory") RefreshInventoryUi(); if (_activePanel == "craft") RefreshCraftList(); };
        eb.HotbarSlotSelected += _ => RefreshHotbar();
        eb.InteractionPromptChanged += txt => { _promptLbl.Text = txt; _promptLbl.Visible = !string.IsNullOrEmpty(txt) && _activePanel == null; };
        eb.HitmarkerTriggered += lethal => { _crosshair.HitmarkerTimer = 0.22f; _crosshair.HitmarkerLethal = lethal; _crosshair.QueueRedraw(); };
        eb.ActivePoiChanged += poi => _poiLbl.Text = string.IsNullOrEmpty(poi) ? "Дикие земли" : poi;
        eb.WorldEventBannerRaised += (txt, dur) => { _eventBannerLbl.Text = txt; _eventBannerLbl.Visible = true; _bannerTimer = dur; };
        eb.NotificationRaised += AddToast;
        eb.KillFeedAdded += AddKillFeed;
        eb.ChatMessageReceived += AddChatLine;
        eb.ContainerOpened += c => { _openContainer = c; OpenPanel("inventory"); };
        eb.StationOpened += s => { _openStation = s; OpenPanel("station"); };
        eb.TraderOpened += () => OpenPanel("trader");
        eb.CodeLockPromptRequested += s => { _codelockTarget = s; _pinInput.Text = ""; OpenPanel("codelock"); };
        eb.PlayerStatusChanged += st =>
        {
            if (st == "dead") OpenPanel("dead");
            else if (st == "alive" && _activePanel == "dead") ClosePanels();
        };
        _session.Crafting.QueueUpdated += () => { if (_activePanel == "craft") RefreshCraftQueue(); };
        _session.Stations.StationUpdated += _ => { if (_activePanel == "station") RefreshStationUi(); };
    }

    public override void _UnhandledInput(InputEvent ev)
    {
        if (_session.Player.Vitals.Status == "dead") return;

        if (ev.IsActionPressed("console"))
        {
            TogglePanel("console");
            return;
        }
        if (ev.IsActionPressed("chat") && _activePanel == null)
        {
            _chatPanel.Visible = true;
            _chatInput.Visible = true;
            _chatInput.GrabFocus();
            _session.Player.ControlsLocked = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            return;
        }
        if (ev is InputEventKey ke && ke.Pressed && ke.Keycode == Key.Escape)
        {
            if (_chatInput.HasFocus()) { CloseChatInput(); return; }
            if (_activePanel != null) ClosePanels();
            else OpenPanel("pause");
            return;
        }
        if (_chatInput.HasFocus() || (_activePanel == "console" && _consoleInput.HasFocus())) return;

        if (ev.IsActionPressed("inventory")) { TogglePanel("inventory"); return; }
        if (ev.IsActionPressed("crafting")) { TogglePanel("craft"); return; }
        if (ev.IsActionPressed("tech_tree")) { TogglePanel("techtree"); return; }
        if (ev.IsActionPressed("map")) { TogglePanel("map"); return; }
        if (ev.IsActionPressed("social")) { TogglePanel("social"); return; }

        // Right-Click special wheels for building_plan & hammer
        if (_activePanel == null && ev.IsActionPressed("aim"))
        {
            var def = _session.Player.Inventory.GetActiveItemDef();
            if (def?.Id == "building_plan")
            {
                OpenPanel("build_wheel");
            }
            else if (def?.Id == "hammer" && _session.Player.InteractRay.IsColliding())
            {
                var col = _session.Player.InteractRay.GetCollider() as Node;
                if (col != null && col.HasMeta("structure_id") &&
                    _session.Building.Structures.TryGetValue(col.GetMeta("structure_id").AsString(), out var st))
                {
                    _hammerTarget = st;
                    OpenPanel("hammer_wheel");
                }
            }
        }
    }

    private void CloseChatInput()
    {
        _chatInput.ReleaseFocus();
        _chatInput.Visible = false;
        if (_activePanel == null)
        {
            _session.Player.ControlsLocked = false;
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_bannerTimer > 0f)
        {
            _bannerTimer -= dt;
            if (_bannerTimer <= 0f) _eventBannerLbl.Visible = false;
        }

        // Compass + Time + FPS
        float deg = (Mathf.RadToDeg(-_session.Player.BodyYaw) % 360f + 360f) % 360f;
        string dir = deg switch
        {
            < 22.5f or >= 337.5f => "N",
            < 67.5f => "NE",
            < 112.5f => "E",
            < 157.5f => "SE",
            < 202.5f => "S",
            < 247.5f => "SW",
            < 292.5f => "W",
            _ => "NW",
        };
        int hour = (int)(_session.Weather.TimeOfDay * 24f);
        int min = (int)((_session.Weather.TimeOfDay * 24f - hour) * 60f);
        string grid = WorldNoise.GetMapGridCoord(_session.Player.GlobalPosition.X, _session.Player.GlobalPosition.Z);
        _compassLbl.Text = $"[ {dir} • {deg:000}° ]   {grid}   |   {hour:00}:{min:00}";
        _weatherLbl.Text = $"{_session.Weather.CurrentWeather.ToUpperInvariant()} • {_session.Player.Vitals.Temperature:0}°C";
        _fpsLbl.Visible = GameConfig.Instance.Current.ShowFps;
        if (_fpsLbl.Visible) _fpsLbl.Text = $"{Engine.GetFramesPerSecond()} FPS";

        bool wounded = _session.Player.Vitals.Status == "wounded";
        _bleedVignette.Visible = wounded || _session.Player.Vitals.Bleeding > 0.5f || _session.Player.Vitals.Hp < 28f;
        if (_bleedVignette.Visible)
        {
            float alpha = wounded ? 0.42f : Math.Clamp((30f - _session.Player.Vitals.Hp) / 90f, 0.08f, 0.28f);
            _bleedVignette.Color = new Color(0.65f, 0.04f, 0.04f, alpha);
        }
    }

    private void TogglePanel(string panel)
    {
        if (_activePanel == panel) ClosePanels();
        else OpenPanel(panel);
    }

    private void OpenPanel(string panel)
    {
        _activePanel = panel;
        _invModal.Visible = panel == "inventory";
        _craftModal.Visible = panel == "craft";
        _techModal.Visible = panel == "techtree";
        _mapModal.Visible = panel == "map";
        _stationModal.Visible = panel == "station";
        _traderModal.Visible = panel == "trader";
        _socialModal.Visible = panel == "social";
        _buildModal.Visible = panel == "build_wheel";
        _hammerModal.Visible = panel == "hammer_wheel";
        _codelockModal.Visible = panel == "codelock";
        _deathModal.Visible = panel == "dead";
        _pauseModal.Visible = panel == "pause";
        _consoleModal.Visible = panel == "console";

        _promptLbl.Visible = false;
        _crosshair.Visible = false;
        _session.Player.ControlsLocked = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;

        switch (panel)
        {
            case "inventory": RefreshInventoryUi(); break;
            case "craft": RefreshCraftList(); RefreshCraftQueue(); break;
            case "techtree": RefreshTechTree(); break;
            case "map": _mapModal.BindSession(_session); _mapModal.QueueRedraw(); break;
            case "station": RefreshStationUi(); break;
            case "trader": RefreshTraderUi(); break;
            case "social": RefreshSocialUi(); break;
            case "dead": RefreshDeathUi(); break;
            case "console": _consoleInput.GrabFocus(); break;
        }
    }

    private void ClosePanels()
    {
        _activePanel = null;
        _openContainer = null;
        _openStation = null;
        _selectedSlot = null;
        _invModal.Visible = _craftModal.Visible = _techModal.Visible = _mapModal.Visible =
            _stationModal.Visible = _traderModal.Visible = _socialModal.Visible = _buildModal.Visible =
            _hammerModal.Visible = _codelockModal.Visible = _deathModal.Visible = _pauseModal.Visible = _consoleModal.Visible = false;
        _crosshair.Visible = true;
        if (_session.Vehicles.ActiveVehicleId == null)
            _session.Player.ControlsLocked = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void BuildHud()
    {
        var hudRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        hudRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(hudRoot);

        _bleedVignette = new ColorRect { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _bleedVignette.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hudRoot.AddChild(_bleedVignette);

        _crosshair = new CrosshairCanvas { MouseFilter = Control.MouseFilterEnum.Ignore };
        _crosshair.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        hudRoot.AddChild(_crosshair);

        // Top Compass + POI + FPS
        var topBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        topBox.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        topBox.OffsetTop = 10;
        hudRoot.AddChild(topBox);

        _compassLbl = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _compassLbl.AddThemeFontSizeOverride("font_size", 15);
        _poiLbl = new Label { Text = "Дикие земли", HorizontalAlignment = HorizontalAlignment.Center };
        _poiLbl.AddThemeColorOverride("font_color", new Color(0.96f, 0.68f, 0.28f));
        _weatherLbl = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _weatherLbl.AddThemeFontSizeOverride("font_size", 11);
        _weatherLbl.AddThemeColorOverride("font_color", new Color(0.72f, 0.78f, 0.84f));
        topBox.AddChild(_compassLbl);
        topBox.AddChild(_poiLbl);
        topBox.AddChild(_weatherLbl);

        _eventBannerLbl = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center };
        _eventBannerLbl.AddThemeFontSizeOverride("font_size", 18);
        _eventBannerLbl.AddThemeColorOverride("font_color", new Color(1f, 0.45f, 0.16f));
        topBox.AddChild(_eventBannerLbl);

        _fpsLbl = new Label { HorizontalAlignment = HorizontalAlignment.Right };
        _fpsLbl.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        _fpsLbl.OffsetLeft = -110; _fpsLbl.OffsetRight = -16; _fpsLbl.OffsetTop = 10;
        _fpsLbl.AddThemeColorOverride("font_color", new Color(0.55f, 0.95f, 0.55f));
        hudRoot.AddChild(_fpsLbl);

        // Top-right Killfeed & Notifications
        var trBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        trBox.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        trBox.OffsetLeft = -330; trBox.OffsetRight = -16; trBox.OffsetTop = 42;
        hudRoot.AddChild(trBox);
        _killfeedBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _notifBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        trBox.AddChild(_killfeedBox);
        trBox.AddChild(_notifBox);

        // Center Interaction Prompt
        _promptLbl = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center };
        _promptLbl.SetAnchorsPreset(Control.LayoutPreset.Center);
        _promptLbl.OffsetLeft = -240; _promptLbl.OffsetRight = 240; _promptLbl.OffsetTop = 46;
        _promptLbl.AddThemeFontSizeOverride("font_size", 16);
        _promptLbl.AddThemeColorOverride("font_color", new Color(0.98f, 0.85f, 0.48f));
        hudRoot.AddChild(_promptLbl);

        // Bottom-Left Vitals Card
        var vitPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        vitPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        vitPanel.OffsetLeft = 16; vitPanel.OffsetBottom = -16; vitPanel.OffsetTop = -175; vitPanel.OffsetRight = 270;
        vitPanel.AddThemeStyleboxOverride("panel", Box(new Color(0.06f, 0.07f, 0.09f, 0.84f), new Color(0.26f, 0.29f, 0.34f)));
        hudRoot.AddChild(vitPanel);

        var vv = new VBoxContainer();
        vv.AddThemeConstantOverride("separation", 4);
        vitPanel.AddChild(vv);

        (ProgressBar Bar, Label Lbl) MakeBar(string prefix, Color fill, float max)
        {
            var r = new HBoxContainer();
            var lbl = new Label { Text = prefix, CustomMinimumSize = new Vector2(88, 0) };
            lbl.AddThemeFontSizeOverride("font_size", 12);
            var bar = new ProgressBar { MaxValue = max, ShowPercentage = false, CustomMinimumSize = new Vector2(140, 14), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = fill });
            bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0.14f, 0.16f, 0.19f) });
            r.AddChild(lbl); r.AddChild(bar);
            vv.AddChild(r);
            return (bar, lbl);
        }

        (_hpBar, _hpVal) = MakeBar("HP 100", new Color(0.24f, 0.78f, 0.34f), 100f);
        (_hunBar, _hunVal) = MakeBar("Еда 500", new Color(0.88f, 0.56f, 0.16f), GameConstants.MaxHunger);
        (_thiBar, _thiVal) = MakeBar("Вода 250", new Color(0.20f, 0.66f, 0.92f), GameConstants.MaxThirst);
        (_radBar, _radVal) = MakeBar("Рад 0", new Color(0.75f, 0.88f, 0.18f), 150f);
        (_oxBar, _) = MakeBar("Кислород", new Color(0.45f, 0.88f, 0.96f), 100f);
        (_xpBar, _lvlVal) = MakeBar("LVL 1", new Color(0.68f, 0.45f, 0.95f), 120f);
        _tempVal = new Label { Text = "20°C" };
        _tempVal.AddThemeFontSizeOverride("font_size", 12);
        vv.AddChild(_tempVal);

        // Bottom-Center 6-Slot Hotbar + Ammo Badge
        var botCenter = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        botCenter.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        botCenter.OffsetBottom = -16; botCenter.OffsetTop = -112;
        hudRoot.AddChild(botCenter);

        _ammoBadge = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _ammoBadge.AddThemeFontSizeOverride("font_size", 14);
        _ammoBadge.AddThemeColorOverride("font_color", new Color(0.95f, 0.78f, 0.35f));
        botCenter.AddChild(_ammoBadge);

        var hotCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        botCenter.AddChild(hotCenter);
        _hotbarRow = new HBoxContainer();
        _hotbarRow.AddThemeConstantOverride("separation", 6);
        hotCenter.AddChild(_hotbarRow);

        for (int i = 0; i < InventorySystem.HotbarSlotsCount; i++)
        {
            int idx = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(68, 68),
                FocusMode = Control.FocusModeEnum.None,
                IconAlignment = HorizontalAlignment.Center,
                ExpandIcon = true,
            };
            btn.Pressed += () => _session.Player.Inventory.SelectHotbar(idx);
            _hotbarBtns[i] = btn;
            _hotbarRow.AddChild(btn);
        }

        // Bottom-Left-Above Chat box
        _chatPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _chatPanel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        _chatPanel.OffsetLeft = 16; _chatPanel.OffsetBottom = -188; _chatPanel.OffsetTop = -345; _chatPanel.OffsetRight = 340;
        _chatPanel.AddThemeStyleboxOverride("panel", Box(new Color(0.05f, 0.06f, 0.08f, 0.45f), new Color(0.2f, 0.22f, 0.25f, 0.4f)));
        hudRoot.AddChild(_chatPanel);

        var chatVb = new VBoxContainer();
        _chatPanel.AddChild(chatVb);
        _chatLogBox = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        chatVb.AddChild(_chatLogBox);
        _chatInput = new LineEdit { Visible = false, PlaceholderText = "[Enter] Написать в чат..." };
        _chatInput.TextSubmitted += txt =>
        {
            if (!string.IsNullOrWhiteSpace(txt)) NetworkManager.Instance.BroadcastChat("global", txt.Trim());
            _chatInput.Text = "";
            CloseChatInput();
        };
        chatVb.AddChild(_chatInput);
    }

    private void BuildModals()
    {
        var modalHost = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        modalHost.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(modalHost);

        // 1. Inventory & Loot Modal (Tab)
        _invModal = CreateModalShell(modalHost, "ИНВЕНТАРЬ И СНАРЯЖЕНИЕ [TAB]");
        var invHbox = new HBoxContainer();
        invHbox.AddThemeConstantOverride("separation", 18);
        invHbox.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        GetModalBody(_invModal).AddChild(invHbox);

        var leftInv = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        leftInv.AddThemeConstantOverride("separation", 8);
        invHbox.AddChild(leftInv);

        _equipTotalsLbl = new Label { Text = "Броня: 0 | Рад.защита: 0% | Холод: 0%" };
        leftInv.AddChild(_equipTotalsLbl);
        leftInv.AddChild(new Label { Text = "Экипировка (8 слотов):" });
        _invEquipGrid = new GridContainer { Columns = 8 };
        leftInv.AddChild(_invEquipGrid);

        leftInv.AddChild(new Label { Text = "Рюкзак (24 слота):" });
        _invMainGrid = new GridContainer { Columns = 6 };
        leftInv.AddChild(_invMainGrid);

        leftInv.AddChild(new Label { Text = "Пояс (1-6):" });
        _invHotbarGrid = new GridContainer { Columns = 6 };
        leftInv.AddChild(_invHotbarGrid);

        var actRow = new HBoxContainer();
        actRow.AddThemeConstantOverride("separation", 8);
        leftInv.AddChild(actRow);
        void InvAct(string lbl, Action cb) { var b = new Button { Text = lbl }; b.Pressed += cb; actRow.AddChild(b); }
        InvAct("Использовать / Надеть", UseSelectedInvItem);
        InvAct("Разделить (Split)", () => { if (_selectedSlot is { } sl && sl.Zone is "main" or "hotbar") _session.Player.Inventory.SplitStack(sl.Zone, sl.Idx); });
        InvAct("Выбросить (Drop)", () => { if (_selectedSlot is { } sl && sl.Zone is "main" or "hotbar") { _session.DropInventoryItem(sl.Zone, sl.Idx); _selectedSlot = null; } });
        _selectedItemTitle = new Label { Text = "Выберите предмет" };
        _selectedItemDesc = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        leftInv.AddChild(_selectedItemTitle);
        leftInv.AddChild(_selectedItemDesc);

        _lootSidePanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(360, 0) };
        _lootSidePanel.AddThemeStyleboxOverride("panel", Box(new Color(0.11f, 0.13f, 0.16f), new Color(0.85f, 0.48f, 0.16f)));
        invHbox.AddChild(_lootSidePanel);
        var lv = new VBoxContainer();
        _lootSidePanel.AddChild(lv);
        _lootTitleLbl = new Label { Text = "Контейнер" };
        lv.AddChild(_lootTitleLbl);
        _lootGrid = new GridContainer { Columns = 4 };
        lv.AddChild(_lootGrid);
        var takeAllBtn = new Button { Text = "ВЗЯТЬ ВСЁ" };
        takeAllBtn.Pressed += TakeAllLoot;
        lv.AddChild(takeAllBtn);

        // 2. Crafting Modal (Q)
        _craftModal = CreateModalShell(modalHost, "КРАФТ И ВЕРСТАК [Q]");
        var craftBody = GetModalBody(_craftModal);
        var craftTop = new HBoxContainer();
        craftBody.AddChild(craftTop);
        foreach (var cat in new[] { "all", "tool", "weapon", "ammo", "armor", "medical", "building", "resource" })
        {
            string c = cat;
            var b = new Button { Text = c.ToUpperInvariant() };
            b.Pressed += () => { _craftCategory = c; RefreshCraftList(); };
            craftTop.AddChild(b);
        }
        _craftSearch = new LineEdit { PlaceholderText = "Поиск рецепта...", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _craftSearch.TextChanged += _ => RefreshCraftList();
        craftTop.AddChild(_craftSearch);

        var craftSplit = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        craftBody.AddChild(craftSplit);
        var cs1 = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.6f };
        craftSplit.AddChild(cs1);
        _craftListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        cs1.AddChild(_craftListBox);
        var cs2 = new ScrollContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        craftSplit.AddChild(cs2);
        _craftQueueBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        cs2.AddChild(_craftQueueBox);

        // 3. Tech Tree Modal (T)
        _techModal = CreateModalShell(modalHost, "ДЕРЕВО ИССЛЕДОВАНИЙ [T]");
        var techBody = GetModalBody(_techModal);
        var techTabs = new HBoxContainer();
        techBody.AddChild(techTabs);
        for (int t = 1; t <= 3; t++)
        {
            int tier = t;
            var b = new Button { Text = $"Верстак Tier {t}" };
            b.Pressed += () => { _techTierTab = tier; RefreshTechTree(); };
            techTabs.AddChild(b);
        }
        var techScroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        techBody.AddChild(techScroll);
        _techListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        techScroll.AddChild(_techListBox);

        // 4. World Map (G)
        _mapModal = new WorldMapUI { Visible = false };
        _mapModal.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        modalHost.AddChild(_mapModal);

        // 5. Station / Recycler / Research Modal
        _stationModal = CreateModalShell(modalHost, "СТАНЦИЯ ОБРАБОТКИ");
        var stBody = GetModalBody(_stationModal);
        _stationTitleLbl = new Label { Text = "Костёр / Печь" };
        _stationStatusLbl = new Label { Text = "" };
        _stationSlotsBox = new HBoxContainer();
        _stationSlotsBox.AddThemeConstantOverride("separation", 8);
        var stActions = new HBoxContainer();
        _stationToggleBtn = new Button { Text = "ВКЛЮЧИТЬ / ЗАЖЕЧЬ" };
        _stationToggleBtn.Pressed += () => { if (_openStation != null) _session.Stations.ToggleStation(_openStation.Id, _openStation.Type); };
        var addWoodBtn = new Button { Text = "+Топливо (Дерево)" };
        addWoodBtn.Pressed += () => TransferResourceToStation(0, "wood", 25);
        var addOreBtn = new Button { Text = "+Руда / Мясо / Предмет" };
        addOreBtn.Pressed += AutoFillStationInputs;
        var takeOutBtn = new Button { Text = "Забрать результат" };
        takeOutBtn.Pressed += TakeStationOutputs;
        stActions.AddChild(_stationToggleBtn); stActions.AddChild(addWoodBtn); stActions.AddChild(addOreBtn); stActions.AddChild(takeOutBtn);
        stBody.AddChild(_stationTitleLbl);
        stBody.AddChild(_stationStatusLbl);
        stBody.AddChild(_stationSlotsBox);
        stBody.AddChild(stActions);

        // 6. Trader Modal
        _traderModal = CreateModalShell(modalHost, "ТОРГОВЕЦ БЕЗОПАСНОЙ ЗОНЫ");
        var trScroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        GetModalBody(_traderModal).AddChild(trScroll);
        _traderListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        trScroll.AddChild(_traderListBox);

        // 7. Social / Clan & Achievements (U)
        _socialModal = CreateModalShell(modalHost, "КЛАН И ДОСТИЖЕНИЯ [U]");
        var socBody = GetModalBody(_socialModal);
        var clanCreateRow = new HBoxContainer();
        _clanNameEdit = new LineEdit { PlaceholderText = "Название клана", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _clanTagEdit = new LineEdit { PlaceholderText = "ТЕГ", CustomMinimumSize = new Vector2(80, 0) };
        var clanBtn = new Button { Text = "Создать клан" };
        clanBtn.Pressed += CreateOrLeaveClan;
        clanCreateRow.AddChild(_clanNameEdit); clanCreateRow.AddChild(_clanTagEdit); clanCreateRow.AddChild(clanBtn);
        socBody.AddChild(clanCreateRow);
        var socScroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        socBody.AddChild(socScroll);
        _socialListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        socScroll.AddChild(_socialListBox);

        // 8. Building Plan Selection Modal (Right-Click)
        _buildModal = CreateModalShell(modalHost, "ВЫБОР ПОСТРОЙКИ (ПЛАН)", 780, 480);
        var bGrid = new GridContainer { Columns = 5 };
        bGrid.AddThemeConstantOverride("h_separation", 8); bGrid.AddThemeConstantOverride("v_separation", 8);
        GetModalBody(_buildModal).AddChild(bGrid);
        foreach (var pieceId in GameData.Instance.BuildRadialOrder)
        {
            string pid = pieceId;
            string lbl = GameData.Instance.BuildingConfig.TryGetValue(pid, out var cfg) ? $"{cfg.Label}\n({cfg.WoodCost} дер.)" : pid;
            var btn = new Button { Text = lbl, CustomMinimumSize = new Vector2(132, 54) };
            btn.Pressed += () => { _session.Building.SelectedBuildType = pid; ClosePanels(); };
            bGrid.AddChild(btn);
        }

        // 9. Hammer Menu (Right-Click)
        _hammerModal = CreateModalShell(modalHost, "МЕНЮ КИЯНКИ", 420, 300);
        var hamBody = GetModalBody(_hammerModal);
        void HamBtn(string t, Action cb) { var b = new Button { Text = t, CustomMinimumSize = new Vector2(0, 42) }; b.Pressed += () => { cb(); ClosePanels(); }; hamBody.AddChild(b); }
        HamBtn("Улучшить (Upgrade)", () => { if (_hammerTarget != null) _session.Building.TryUpgradeStructure(_hammerTarget.Id); });
        HamBtn("Починить (Repair)", () => { if (_hammerTarget != null) _session.Building.TryRepairStructure(_hammerTarget.Id); });
        HamBtn("Установить / Открыть Код-замок", () => { if (_hammerTarget != null) { _codelockTarget = _hammerTarget; OpenPanel("codelock"); } });
        HamBtn("Снести постройку (Demolish)", () => { if (_hammerTarget != null) _session.Building.DemolishStructure(_hammerTarget.Id); });

        // 10. Code Lock PIN Modal
        _codelockModal = CreateModalShell(modalHost, "КОДОВЫЙ ЗАМОК", 340, 210);
        var clBody = GetModalBody(_codelockModal);
        _pinInput = new LineEdit { PlaceholderText = "Введите 4-значный PIN", MaxLength = 4 };
        var pinOk = new Button { Text = "Подтвердить PIN", CustomMinimumSize = new Vector2(0, 42) };
        pinOk.Pressed += () =>
        {
            if (_codelockTarget != null && _pinInput.Text.Length >= 4)
                _session.Building.ToggleCodeLock(_codelockTarget.Id, _pinInput.Text);
            ClosePanels();
        };
        clBody.AddChild(_pinInput);
        clBody.AddChild(pinOk);

        // 11. Death / Respawn Modal
        _deathModal = CreateModalShell(modalHost, "ВЫ ПОГИБЛИ", 520, 420, false);
        var dBody = GetModalBody(_deathModal);
        _deathCauseLbl = new Label { Text = "Причина смерти" };
        _deathStatsLbl = new Label { Text = "" };
        dBody.AddChild(_deathCauseLbl); dBody.AddChild(_deathStatsLbl);
        _bagRespawnList = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        dBody.AddChild(_bagRespawnList);
        var beachBtn = new Button { Text = "ВОЗРОДИТЬСЯ НА БЕРЕГУ", CustomMinimumSize = new Vector2(0, 48) };
        beachBtn.Pressed += () => { _session.RespawnPlayer(null); ClosePanels(); };
        dBody.AddChild(beachBtn);

        // 12. Pause Modal (Esc)
        _pauseModal = CreateModalShell(modalHost, "ПАУЗА", 380, 320);
        var pBody = GetModalBody(_pauseModal);
        void PauseBtn(string t, Action cb) { var b = new Button { Text = t, CustomMinimumSize = new Vector2(0, 44) }; b.Pressed += cb; pBody.AddChild(b); }
        PauseBtn("Продолжить игру", ClosePanels);
        PauseBtn("Сохранить мир (SQLite)", () => { _session.SaveNow(); EventBus.Instance.EmitNotification("Сохранено", "Мир записан в БД.", "success"); ClosePanels(); });
        PauseBtn("Выйти в главное меню", () => { _session.SaveNow(); NetworkManager.Instance.Disconnect(); ReturnToMainMenuRequested?.Invoke(); });

        // 13. Developer Console (F1)
        _consoleModal = CreateModalShell(modalHost, "КОНСОЛЬ АДМИНИСТРАТОРА [F1]", 720, 420);
        var cBody = GetModalBody(_consoleModal);
        _consoleLog = new RichTextLabel { SizeFlagsVertical = Control.SizeFlags.ExpandFill, Text = "Введите 'help' для списка команд.\n" };
        _consoleInput = new LineEdit { PlaceholderText = "Команда (напр. give assault_rifle 1, airdrop, heli, time 0.5)..." };
        _consoleInput.TextSubmitted += txt =>
        {
            string res = _session.ExecuteConsoleCommand(txt);
            _consoleLog.AppendText($"> {txt}\n{res}\n");
            _consoleInput.Text = "";
        };
        cBody.AddChild(_consoleLog);
        cBody.AddChild(_consoleInput);
    }

    private Control CreateModalShell(Control parent, string title, int w = 960, int h = 620, bool closable = true)
    {
        var overlay = new CenterContainer { Visible = false };
        overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        parent.AddChild(overlay);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(w, h) };
        panel.AddThemeStyleboxOverride("panel", Box(new Color(0.07f, 0.08f, 0.10f, 0.96f), new Color(0.84f, 0.44f, 0.16f), 6, 2));
        overlay.AddChild(panel);

        var vbox = new VBoxContainer { Name = "BodyVBox" };
        vbox.AddThemeConstantOverride("separation", 10);
        panel.AddChild(vbox);

        var hdr = new HBoxContainer();
        var tLbl = new Label { Text = title, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        tLbl.AddThemeFontSizeOverride("font_size", 18);
        tLbl.AddThemeColorOverride("font_color", new Color(0.96f, 0.66f, 0.28f));
        hdr.AddChild(tLbl);
        if (closable)
        {
            var close = new Button { Text = "✕", CustomMinimumSize = new Vector2(36, 32) };
            close.Pressed += ClosePanels;
            hdr.AddChild(close);
        }
        vbox.AddChild(hdr);
        vbox.AddChild(new HSeparator());
        return overlay;
    }

    private static VBoxContainer GetModalBody(Control shell) => shell.GetChild(0).GetNode<VBoxContainer>("BodyVBox");

    private void RefreshVitals()
    {
        var v = _session.Player.Vitals;
        _hpBar.Value = v.Hp; _hpVal.Text = $"HP {v.Hp:0}";
        _hunBar.Value = v.Hunger; _hunVal.Text = $"Еда {v.Hunger:0}";
        _thiBar.Value = v.Thirst; _thiVal.Text = $"Вода {v.Thirst:0}";
        _radBar.Value = v.Radiation; _radVal.Text = $"Рад {v.Radiation:0}";
        _oxBar.Value = v.Oxygen;
        _xpBar.MaxValue = v.XpForNextLevel();
        _xpBar.Value = v.Xp;
        _lvlVal.Text = $"LVL {v.Level}";
        _tempVal.Text = $"{v.Temperature:0}°C" + (v.Bleeding > 0.2f ? $" | КРОВЬ {v.Bleeding:0}" : "");
    }

    private void RefreshHotbar()
    {
        var inv = _session.Player.Inventory;
        for (int i = 0; i < InventorySystem.HotbarSlotsCount; i++)
        {
            var st = inv.Hotbar[i];
            var b = _hotbarBtns[i];
            bool sel = i == inv.SelectedHotbarIndex;
            b.AddThemeStyleboxOverride("normal", Box(
                sel ? new Color(0.24f, 0.16f, 0.09f, 0.94f) : new Color(0.08f, 0.09f, 0.12f, 0.88f),
                sel ? new Color(0.96f, 0.56f, 0.18f) : new Color(0.28f, 0.31f, 0.36f), 4, sel ? 2 : 1));
            if (st != null)
            {
                var def = GameData.Instance.GetItem(st.ItemId);
                b.Icon = MaterialBank.Instance.GetItemIcon(def?.IconKey ?? st.ItemId);
                b.Text = st.Qty > 1 ? $"x{st.Qty}" : st.Ammo != null ? $"{st.Ammo}" : "";
            }
            else
            {
                b.Icon = null;
                b.Text = $"{i + 1}";
            }
        }
        var active = inv.GetActiveHotbarStack();
        var adef = inv.GetActiveItemDef();
        if (active != null && adef?.IsRanged == true)
        {
            int reserve = string.IsNullOrEmpty(adef.AmmoId) ? 0 : inv.CountItem(adef.AmmoId);
            _ammoBadge.Text = $"{adef.Name}: {active.Ammo ?? 0} / {reserve}";
        }
        else _ammoBadge.Text = adef?.Name ?? "";
    }

    private void RefreshInventoryUi()
    {
        var inv = _session.Player.Inventory;
        var (armor, rad, cold) = inv.GetEquipmentTotals();
        _equipTotalsLbl.Text = $"Броня: {armor:0}  |  Защита от радиации: {rad * 100f:0}%  |  Защита от холода: {cold * 100f:0}%";

        void Populate(GridContainer grid, string zone, int count)
        {
            foreach (var c in grid.GetChildren()) c.QueueFree();
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                var st = inv.GetSlot(zone, idx);
                var b = MakeSlotButton(st, zone == "equip" ? InventorySystem.EquipKeys[idx] : "", _selectedSlot == (zone, idx));
                b.Pressed += () => OnSlotClicked(zone, idx);
                grid.AddChild(b);
            }
        }
        Populate(_invEquipGrid, "equip", InventorySystem.EquipKeys.Length);
        Populate(_invMainGrid, "main", InventorySystem.MainSlotsCount);
        Populate(_invHotbarGrid, "hotbar", InventorySystem.HotbarSlotsCount);

        _lootSidePanel.Visible = _openContainer != null;
        if (_openContainer != null)
        {
            _lootTitleLbl.Text = _openContainer.Label ?? _openContainer.Type;
            foreach (var c in _lootGrid.GetChildren()) c.QueueFree();
            for (int i = 0; i < _openContainer.Items.Count; i++)
            {
                int idx = i;
                var st = _openContainer.Items[i];
                var b = MakeSlotButton(st, "", false);
                b.Pressed += () =>
                {
                    if (st != null && _session.Player.Inventory.AddItemStack(st))
                    {
                        _openContainer.Items[idx] = null;
                        AudioManager.Instance.PlaySfx("pickup");
                        RefreshInventoryUi();
                    }
                };
                _lootGrid.AddChild(b);
            }
        }
    }

    private Button MakeSlotButton(ItemStack? st, string placeholder, bool selected)
    {
        var b = new Button { CustomMinimumSize = new Vector2(64, 64), ExpandIcon = true, IconAlignment = HorizontalAlignment.Center };
        b.AddThemeStyleboxOverride("normal", Box(
            selected ? new Color(0.28f, 0.18f, 0.10f) : new Color(0.12f, 0.14f, 0.18f),
            selected ? new Color(0.98f, 0.62f, 0.22f) : new Color(0.28f, 0.32f, 0.38f)));
        if (st != null)
        {
            var def = GameData.Instance.GetItem(st.ItemId);
            b.Icon = MaterialBank.Instance.GetItemIcon(def?.IconKey ?? st.ItemId);
            b.Text = st.Qty > 1 ? $"x{st.Qty}" : st.Ammo != null ? $"{st.Ammo}" : "";
            b.TooltipText = $"{def?.Name ?? st.ItemId}\n{def?.Description ?? ""}";
        }
        else b.Text = placeholder;
        return b;
    }

    private void OnSlotClicked(string zone, int idx)
    {
        if (_selectedSlot == null)
        {
            var st = _session.Player.Inventory.GetSlot(zone, idx);
            if (st == null) return;
            _selectedSlot = (zone, idx);
            var def = GameData.Instance.GetItem(st.ItemId);
            _selectedItemTitle.Text = def?.Name ?? st.ItemId;
            _selectedItemDesc.Text = def?.Description ?? "";
        }
        else
        {
            if (_selectedSlot != (zone, idx))
                _session.Player.Inventory.MoveOrSwap(_selectedSlot.Value.Zone, _selectedSlot.Value.Idx, zone, idx);
            _selectedSlot = null;
            AudioManager.Instance.PlaySfx("click");
        }
        RefreshInventoryUi();
    }

    private void UseSelectedInvItem()
    {
        if (_selectedSlot is not { } sl) return;
        var inv = _session.Player.Inventory;
        var st = inv.GetSlot(sl.Zone, sl.Idx);
        var def = st != null ? GameData.Instance.GetItem(st.ItemId) : null;
        if (st == null || def == null) return;

        if (def.EquipSlot != null)
        {
            int eqIdx = Array.IndexOf(InventorySystem.EquipKeys, def.EquipSlot);
            if (eqIdx >= 0) inv.MoveOrSwap(sl.Zone, sl.Idx, "equip", eqIdx);
        }
        else if (def.Category is "consumable" or "medical" && _session.Player.Vitals.UseConsumableOrMedical(def))
        {
            st.Qty -= 1;
            if (st.Qty <= 0) inv.SetSlot(sl.Zone, sl.Idx, null);
            EventBus.Instance.EmitInventoryChanged();
        }
        _selectedSlot = null;
        RefreshInventoryUi();
    }

    private void TakeAllLoot()
    {
        if (_openContainer == null) return;
        for (int i = 0; i < _openContainer.Items.Count; i++)
        {
            var st = _openContainer.Items[i];
            if (st != null && _session.Player.Inventory.AddItemStack(st))
                _openContainer.Items[i] = null;
        }
        AudioManager.Instance.PlaySfx("pickup");
        RefreshInventoryUi();
    }

    private void RefreshCraftList()
    {
        foreach (var c in _craftListBox.GetChildren()) c.QueueFree();
        string q = _craftSearch.Text.Trim().ToLowerInvariant();
        foreach (var r in GameData.Instance.Recipes)
        {
            var outDef = GameData.Instance.GetItem(r.OutputItemId);
            if (outDef == null) continue;
            if (_craftCategory != "all" && outDef.Category != _craftCategory) continue;
            if (!string.IsNullOrEmpty(q) && !outDef.Name.ToLowerInvariant().Contains(q)) continue;

            bool unlocked = _session.Crafting.IsRecipeUnlocked(r.Id);
            bool can = _session.Crafting.CanCraft(r);
            var row = new HBoxContainer();
            var ingText = string.Join(", ", r.Ingredients.ConvertAll(i => $"{GameData.Instance.GetItem(i.ItemId)?.Name ?? i.ItemId} {_session.Player.Inventory.CountItem(i.ItemId)}/{i.Qty}"));
            var lbl = new Label { Text = $"{outDef.Name} x{r.OutputQty}  [WB{r.WorkbenchLevel}] — {ingText}", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var btn = new Button { Text = unlocked ? (can ? "КРАФТ" : "Нет рес./WB") : "Заблокировано", Disabled = !can };
            btn.Pressed += () => { _session.Crafting.EnqueueCraft(r.Id, _session.ActiveServer.CraftScale); RefreshCraftList(); };
            row.AddChild(lbl); row.AddChild(btn);
            _craftListBox.AddChild(row);
        }
    }

    private void RefreshCraftQueue()
    {
        foreach (var c in _craftQueueBox.GetChildren()) c.QueueFree();
        _craftQueueBox.AddChild(new Label { Text = $"Очередь крафта ({_session.Crafting.Queue.Count}):" });
        for (int i = 0; i < _session.Crafting.Queue.Count; i++)
        {
            int idx = i;
            var j = _session.Crafting.Queue[i];
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = $"{GameData.Instance.GetItem(j.OutputItemId)?.Name ?? j.OutputItemId} ({j.TimeLeft:0.0}с)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var cancel = new Button { Text = "✕" };
            cancel.Pressed += () => _session.Crafting.CancelJob(idx);
            row.AddChild(cancel);
            _craftQueueBox.AddChild(row);
        }
    }

    private void RefreshTechTree()
    {
        foreach (var c in _techListBox.GetChildren()) c.QueueFree();
        if (!GameData.Instance.TechTrees.TryGetValue(_techTierTab, out var nodes)) return;
        foreach (var n in nodes)
        {
            var r = GameData.Instance.RecipesById.GetValueOrDefault(n.RecipeId);
            var item = r != null ? GameData.Instance.GetItem(r.OutputItemId) : null;
            bool unlocked = _session.Crafting.IsRecipeUnlocked(n.RecipeId);
            bool avail = _session.Crafting.IsTechNodeResearchable(n);
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = $"{item?.Name ?? n.Id}  —  {n.ScrapCost} скрапа", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var btn = new Button { Text = unlocked ? "Изучено" : avail ? $"Изучить ({n.ScrapCost})" : "Нужен верстак/предок", Disabled = unlocked || !avail };
            btn.Pressed += () => { _session.Crafting.UnlockTechNode(n); RefreshTechTree(); };
            row.AddChild(btn);
            _techListBox.AddChild(row);
        }
    }

    private void RefreshStationUi()
    {
        if (_openStation == null) return;
        var st = _session.Stations.GetOrCreate(_openStation.Id, _openStation.Type);
        _stationTitleLbl.Text = _openStation.Type.ToUpperInvariant();
        _stationStatusLbl.Text = st.IsActive ? "Статус: РАБОТАЕТ" : "Статус: Выключено";
        _stationToggleBtn.Text = st.IsActive ? "ОСТАНОВИТЬ" : _openStation.Type == "research_table" ? "ИЗУЧИТЬ ИЗ ИНВЕНТАРЯ" : "ЗАПУСТИТЬ";

        foreach (var c in _stationSlotsBox.GetChildren()) c.QueueFree();
        for (int i = 0; i < st.Slots.Length; i++)
        {
            var item = st.Slots[i];
            string role = _openStation.Type == "recycler" ? (i < 3 ? "Вход" : "Выход") : (i == 0 ? "Топливо" : i <= 2 ? "Вход" : "Выход");
            _stationSlotsBox.AddChild(MakeSlotButton(item, role, false));
        }
    }

    private void TransferResourceToStation(int slotIdx, string itemId, int qty)
    {
        if (_openStation == null) return;
        var st = _session.Stations.GetOrCreate(_openStation.Id, _openStation.Type);
        int take = Math.Min(qty, _session.Player.Inventory.CountItem(itemId));
        if (take <= 0 || !_session.Player.Inventory.ConsumeItem(itemId, take)) return;
        if (st.Slots[slotIdx] == null) st.Slots[slotIdx] = new ItemStack { ItemId = itemId, Qty = take };
        else if (st.Slots[slotIdx]!.ItemId == itemId) st.Slots[slotIdx]!.Qty += take;
        RefreshStationUi();
    }

    private void AutoFillStationInputs()
    {
        if (_openStation == null) return;
        var st = _session.Stations.GetOrCreate(_openStation.Id, _openStation.Type);
        if (_openStation.Type == "research_table")
        {
            foreach (var s in _session.Player.Inventory.Main)
            {
                if (s != null && _session.Crafting.ResearchBlueprintFromItem(s)) { RefreshStationUi(); return; }
            }
            return;
        }
        string[] candidates = _openStation.Type == "campfire"
            ? new[] { "raw_meat" }
            : _openStation.Type == "refinery"
                ? new[] { "crude_oil" }
                : new[] { "metal_ore", "sulfur_ore", "hqm_ore" };
        foreach (var id in candidates)
        {
            if (_session.Player.Inventory.CountItem(id) > 0) { TransferResourceToStation(1, id, 15); return; }
        }
        if (_openStation.Type == "recycler")
        {
            for (int i = 0; i < InventorySystem.MainSlotsCount; i++)
            {
                var s = _session.Player.Inventory.Main[i];
                if (s != null && GameData.Instance.GetRecycleYield(s.ItemId) != null)
                {
                    st.Slots[0] = s.Clone();
                    _session.Player.Inventory.Main[i] = null;
                    EventBus.Instance.EmitInventoryChanged();
                    RefreshStationUi();
                    return;
                }
            }
        }
    }

    private void TakeStationOutputs()
    {
        if (_openStation == null) return;
        var st = _session.Stations.GetOrCreate(_openStation.Id, _openStation.Type);
        for (int i = 3; i < 6; i++)
        {
            if (st.Slots[i] != null && _session.Player.Inventory.AddItemStack(st.Slots[i]!))
                st.Slots[i] = null;
        }
        RefreshStationUi();
    }

    private void RefreshTraderUi()
    {
        foreach (var c in _traderListBox.GetChildren()) c.QueueFree();
        foreach (var off in GameData.Instance.TraderOffers)
        {
            int have = _session.Player.Inventory.CountItem(off.CostItemId);
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = $"{off.Label}  (Цена: {off.CostQty} {GameData.Instance.GetItem(off.CostItemId)?.Name ?? off.CostItemId} | У вас: {have})", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var btn = new Button { Text = "Обменять", Disabled = have < off.CostQty };
            btn.Pressed += () =>
            {
                if (_session.Player.Inventory.ConsumeItem(off.CostItemId, off.CostQty))
                {
                    _session.Player.Inventory.AddItem(off.GiveItemId, off.GiveQty);
                    AudioManager.Instance.PlaySfx("pickup");
                    RefreshTraderUi();
                }
            };
            row.AddChild(btn);
            _traderListBox.AddChild(row);
        }
    }

    private void CreateOrLeaveClan()
    {
        if (_session.PlayerClan != null)
        {
            _session.PlayerClan = null;
        }
        else if (!string.IsNullOrWhiteSpace(_clanNameEdit.Text))
        {
            _session.PlayerClan = new ClanInfo
            {
                Id = $"clan_{Guid.NewGuid():N}"[..8],
                Name = _clanNameEdit.Text.Trim(),
                Tag = string.IsNullOrWhiteSpace(_clanTagEdit.Text) ? "IRON" : _clanTagEdit.Text.Trim().ToUpperInvariant(),
                LeaderId = "local_player",
                MemberIds = new List<string> { "local_player" },
            };
        }
        RefreshSocialUi();
    }

    private void RefreshSocialUi()
    {
        foreach (var c in _socialListBox.GetChildren()) c.QueueFree();
        var clan = _session.PlayerClan;
        _socialListBox.AddChild(new Label { Text = clan != null ? $"Клан: [{clan.Tag}] {clan.Name} (Участников: {clan.MemberIds.Count})" : "Вы не состоите в клане." });
        var v = _session.Player.Vitals;
        _socialListBox.AddChild(new Label { Text = $"Статистика: Деревьев {v.TreesChopped} | Руды {v.OresMined} | Животных {v.AnimalsKilled} | NPC {v.NpcsKilled} | Построек {v.StructuresBuilt} | Крафт {v.ItemsCrafted}" });
        _socialListBox.AddChild(new HSeparator());
        foreach (var ach in GameData.Instance.Achievements)
        {
            bool done = v.UnlockedAchievements.Contains(ach.Id);
            _socialListBox.AddChild(new Label { Text = $"{(done ? "[✓]" : "[ ]")} {ach.Name} — {ach.Desc} (+{ach.XpReward} XP)" });
        }
    }

    private void RefreshDeathUi()
    {
        _deathCauseLbl.Text = $"Причина: {_session.Player.Vitals.LastDeathCause}";
        _deathStatsLbl.Text = $"Уровень: {_session.Player.Vitals.Level} | Убито NPC: {_session.Player.Vitals.NpcsKilled} | Добыто деревьев: {_session.Player.Vitals.TreesChopped}";
        foreach (var c in _bagRespawnList.GetChildren()) c.QueueFree();
        foreach (var bag in _session.SleepingBags)
        {
            var b = new Button { Text = $"Возродиться: {bag.Name} ({WorldNoise.GetMapGridCoord(bag.X, bag.Z)})" };
            b.Pressed += () => { _session.RespawnPlayer(bag.Id); ClosePanels(); };
            _bagRespawnList.AddChild(b);
        }
    }

    private void AddToast(string title, string body, string kind)
    {
        var lbl = new Label { Text = $"[{title}] {body}" };
        lbl.AddThemeFontSizeOverride("font_size", 12);
        lbl.AddThemeColorOverride("font_color", kind switch
        {
            "success" or "achievement" => new Color(0.45f, 0.95f, 0.55f),
            "warn" => new Color(0.98f, 0.72f, 0.28f),
            "error" => new Color(0.96f, 0.32f, 0.32f),
            _ => new Color(0.86f, 0.90f, 0.95f),
        });
        _notifBox.AddChild(lbl);
        GetTree().CreateTimer(4.0).Timeout += () => { if (IsInstanceValid(lbl)) lbl.QueueFree(); };
    }

    private void AddKillFeed(string killer, string victim)
    {
        var lbl = new Label { Text = $"{killer} ✕ {victim}" };
        lbl.AddThemeFontSizeOverride("font_size", 12);
        lbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.48f, 0.42f));
        _killfeedBox.AddChild(lbl);
        GetTree().CreateTimer(6.0).Timeout += () => { if (IsInstanceValid(lbl)) lbl.QueueFree(); };
    }

    private void AddChatLine(string sender, string channel, string text)
    {
        var lbl = new Label { Text = $"[{channel}] {sender}: {text}", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        lbl.AddThemeFontSizeOverride("font_size", 12);
        _chatLogBox.AddChild(lbl);
        while (_chatLogBox.GetChildCount() > 7) _chatLogBox.GetChild(0).QueueFree();
    }
}
