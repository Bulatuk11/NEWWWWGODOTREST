using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Audio;
using IronfallGodot.Core;
using IronfallGodot.Save;

namespace IronfallGodot.UI;

public partial class MainMenuUI : CanvasLayer
{
    public event Action<ServerInfo, string, string, int>? PlayRequested;

    private Control _root = null!;
    private Control _tabServers = null!;
    private Control _tabCharacter = null!;
    private Control _tabWorkshop = null!;
    private Control _tabSettings = null!;
    private Control _loadingOverlay = null!;
    private TextureRect _loadingBg = null!;
    private Label _loadingLabel = null!;

    private VBoxContainer _serverListBox = null!;
    private Label _serverDetailTitle = null!;
    private Label _serverDetailDesc = null!;
    private Label _serverDetailMeta = null!;
    private string _categoryFilter = "all";
    private List<ServerInfo> _servers = new();
    private ServerInfo? _selectedServer;

    private OptionButton _netModeSelect = null!;
    private LineEdit _joinIpEdit = null!;
    private LineEdit _portEdit = null!;

    // Character preview
    private Node3D? _charTurntable;
    private LineEdit _playerNameEdit = null!;
    private OptionButton _hairSelect = null!;

    // Workshop
    private VBoxContainer _skinListBox = null!;
    private LineEdit _skinTitleEdit = null!;
    private OptionButton _skinTargetSelect = null!;
    private ColorPickerButton _skinPrimCol = null!;
    private ColorPickerButton _skinSecCol = null!;

    // Settings controls
    private HSlider _masterSlider = null!, _musicSlider = null!, _sfxSlider = null!, _ambSlider = null!;
    private HSlider _fovSlider = null!, _sensSlider = null!, _drawDistSlider = null!;
    private OptionButton _dispModeOpt = null!, _grassOpt = null!, _crossShapeOpt = null!;
    private CheckBox _vsyncCheck = null!, _fpsCheck = null!;

    private readonly Random _rng = new();

    public override void _Ready()
    {
        Layer = 20;
        BuildUi();
        RefreshServers();
        RefreshWorkshopSkins();
        LoadSettingsIntoUi();
        AudioManager.Instance.PlayMenuMusic();
    }

    public override void _Process(double delta)
    {
        if (_charTurntable != null && _tabCharacter.Visible)
            _charTurntable.RotateY((float)delta * 0.65f);
    }

    public void ShowMenu()
    {
        Visible = true;
        _loadingOverlay.Visible = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        AudioManager.Instance.PlayMenuMusic();
    }

    public void ShowLoading(string message)
    {
        _loadingOverlay.Visible = true;
        _loadingLabel.Text = message;
        string[] imgs =
        {
            "res://assets/textures/loading/loading_arctic_patrol_1797072178558.jpg",
            "res://assets/textures/loading/loading_launch_site_1797072178844.jpg",
            "res://assets/textures/loading/loading_oil_rig_1797072178109.jpg",
        };
        string pick = imgs[_rng.Next(imgs.Length)];
        var tex = MaterialBank.Instance.LoadTexture(pick);
        if (tex != null) _loadingBg.Texture = tex;
    }

    public void HideAll()
    {
        Visible = false;
        _loadingOverlay.Visible = false;
    }

    private static StyleBoxFlat MakePanelStyle(Color bg, Color border, int radius = 4, int bw = 1) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = bw, BorderWidthRight = bw, BorderWidthTop = bw, BorderWidthBottom = bw,
        CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
        CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
        ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10,
    };

    private void BuildUi()
    {
        _root = new Control();
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        // Background artwork + dark gradient tint
        var bg = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Texture = MaterialBank.Instance.LoadTexture("res://assets/textures/loading/loading_launch_site_1797072178844.jpg"),
            Modulate = new Color(0.28f, 0.30f, 0.34f, 1f),
        };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(bg);

        var shade = new ColorRect { Color = new Color(0.05f, 0.06f, 0.08f, 0.72f) };
        shade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(shade);

        var mainMargin = new MarginContainer();
        mainMargin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        mainMargin.AddThemeConstantOverride("margin_left", 36);
        mainMargin.AddThemeConstantOverride("margin_right", 36);
        mainMargin.AddThemeConstantOverride("margin_top", 28);
        mainMargin.AddThemeConstantOverride("margin_bottom", 28);
        _root.AddChild(mainMargin);

        var outerVbox = new VBoxContainer();
        outerVbox.AddThemeConstantOverride("separation", 18);
        mainMargin.AddChild(outerVbox);

        // Top Header + Nav Tabs
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 18);
        outerVbox.AddChild(header);

        var brandBox = new VBoxContainer();
        var titleLbl = new Label { Text = "IRONFALL SURVIVAL" };
        titleLbl.AddThemeFontSizeOverride("font_size", 32);
        titleLbl.AddThemeColorOverride("font_color", new Color(0.95f, 0.56f, 0.22f));
        var subLbl = new Label { Text = "RUST-STYLE 3D SURVIVAL • GODOT 4 .NET EDITION" };
        subLbl.AddThemeFontSizeOverride("font_size", 12);
        subLbl.AddThemeColorOverride("font_color", new Color(0.65f, 0.70f, 0.76f));
        brandBox.AddChild(titleLbl);
        brandBox.AddChild(subLbl);
        header.AddChild(brandBox);

        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddChild(spacer);

        void AddNavBtn(string text, Action onClick)
        {
            var b = new Button { Text = text, CustomMinimumSize = new Vector2(145, 42) };
            b.AddThemeStyleboxOverride("normal", MakePanelStyle(new Color(0.12f, 0.14f, 0.17f, 0.92f), new Color(0.35f, 0.38f, 0.42f)));
            b.AddThemeStyleboxOverride("hover", MakePanelStyle(new Color(0.76f, 0.35f, 0.14f, 0.95f), new Color(0.98f, 0.62f, 0.25f)));
            b.Pressed += () => { AudioManager.Instance.PlaySfx("click"); onClick(); };
            header.AddChild(b);
        }

        AddNavBtn("СЕРВЕРЫ / ИГРА", () => SwitchTab(_tabServers));
        AddNavBtn("ПЕРСОНАЖ", () => SwitchTab(_tabCharacter));
        AddNavBtn("МАСТЕРСКАЯ", () => SwitchTab(_tabWorkshop));
        AddNavBtn("НАСТРОЙКИ", () => SwitchTab(_tabSettings));
        AddNavBtn("ВЫХОД", () => GetTree().Quit());

        // Tab Container area
        var bodyHost = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        outerVbox.AddChild(bodyHost);

        _tabServers = BuildServersTab();
        _tabCharacter = BuildCharacterTab();
        _tabWorkshop = BuildWorkshopTab();
        _tabSettings = BuildSettingsTab();

        bodyHost.AddChild(_tabServers);
        bodyHost.AddChild(_tabCharacter);
        bodyHost.AddChild(_tabWorkshop);
        bodyHost.AddChild(_tabSettings);
        SwitchTab(_tabServers);

        // Loading overlay
        _loadingOverlay = new PanelContainer { Visible = false };
        _loadingOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_loadingOverlay);

        _loadingBg = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            Modulate = new Color(0.65f, 0.65f, 0.65f),
        };
        _loadingBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _loadingOverlay.AddChild(_loadingBg);

        var loadTint = new ColorRect { Color = new Color(0f, 0f, 0f, 0.45f) };
        loadTint.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _loadingOverlay.AddChild(loadTint);

        var loadCenter = new CenterContainer();
        loadCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _loadingOverlay.AddChild(loadCenter);

        var loadPanel = new PanelContainer { CustomMinimumSize = new Vector2(540, 120) };
        loadPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.07f, 0.08f, 0.10f, 0.92f), new Color(0.92f, 0.50f, 0.18f), 6, 2));
        loadCenter.AddChild(loadPanel);

        _loadingLabel = new Label
        {
            Text = "Генерация острова Ironfall...",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _loadingLabel.AddThemeFontSizeOverride("font_size", 20);
        loadPanel.AddChild(_loadingLabel);
    }

    private void SwitchTab(Control active)
    {
        _tabServers.Visible = active == _tabServers;
        _tabCharacter.Visible = active == _tabCharacter;
        _tabWorkshop.Visible = active == _tabWorkshop;
        _tabSettings.Visible = active == _tabSettings;
    }

    private Control BuildServersTab()
    {
        var split = new HBoxContainer();
        split.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        split.AddThemeConstantOverride("separation", 20);

        // Left: Filter + Server List
        var leftPanel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.55f };
        leftPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.90f), new Color(0.24f, 0.27f, 0.31f)));
        split.AddChild(leftPanel);

        var leftVbox = new VBoxContainer();
        leftVbox.AddThemeConstantOverride("separation", 10);
        leftPanel.AddChild(leftVbox);

        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", 8);
        leftVbox.AddChild(filterRow);

        void AddFilter(string label, string cat)
        {
            var b = new Button { Text = label, CustomMinimumSize = new Vector2(105, 32) };
            b.Pressed += () => { _categoryFilter = cat; RefreshServers(); };
            filterRow.AddChild(b);
        }
        AddFilter("Все", "all");
        AddFilter("Официальные", "official");
        AddFilter("Сообщество", "community");
        AddFilter("Модовые", "modded");
        AddFilter("Избранные", "fav");

        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        leftVbox.AddChild(scroll);

        _serverListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _serverListBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_serverListBox);

        // Right: Selected Server + Multiplayer Connect + Launch
        var rightPanel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.0f };
        rightPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.92f), new Color(0.82f, 0.42f, 0.16f)));
        split.AddChild(rightPanel);

        var rightVbox = new VBoxContainer();
        rightVbox.AddThemeConstantOverride("separation", 12);
        rightPanel.AddChild(rightVbox);

        _serverDetailTitle = new Label { Text = "Выберите сервер" };
        _serverDetailTitle.AddThemeFontSizeOverride("font_size", 22);
        _serverDetailTitle.AddThemeColorOverride("font_color", new Color(0.96f, 0.66f, 0.28f));
        rightVbox.AddChild(_serverDetailTitle);

        _serverDetailDesc = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _serverDetailDesc.AddThemeColorOverride("font_color", new Color(0.78f, 0.82f, 0.86f));
        rightVbox.AddChild(_serverDetailDesc);

        _serverDetailMeta = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _serverDetailMeta.AddThemeColorOverride("font_color", new Color(0.62f, 0.68f, 0.74f));
        rightVbox.AddChild(_serverDetailMeta);

        rightVbox.AddChild(new HSeparator());

        rightVbox.AddChild(new Label { Text = "Режим подключения:" });
        _netModeSelect = new OptionButton();
        _netModeSelect.AddItem("Одиночная игра (Локальный мир SQLite)", 0);
        _netModeSelect.AddItem("Создать ENet-сервер (Host)", 1);
        _netModeSelect.AddItem("Подключиться по IP (ENet Client)", 2);
        rightVbox.AddChild(_netModeSelect);

        var ipRow = new HBoxContainer();
        ipRow.AddThemeConstantOverride("separation", 8);
        _joinIpEdit = new LineEdit { Text = "127.0.0.1", PlaceholderText = "IP адрес", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _portEdit = new LineEdit { Text = "7777", PlaceholderText = "Порт", CustomMinimumSize = new Vector2(90, 0) };
        ipRow.AddChild(_joinIpEdit);
        ipRow.AddChild(_portEdit);
        rightVbox.AddChild(ipRow);

        var push = new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        rightVbox.AddChild(push);

        var playBtn = new Button { Text = "ВОЙТИ НА ОСТРОВ", CustomMinimumSize = new Vector2(0, 54) };
        playBtn.AddThemeFontSizeOverride("font_size", 18);
        playBtn.AddThemeStyleboxOverride("normal", MakePanelStyle(new Color(0.78f, 0.34f, 0.12f), new Color(0.98f, 0.64f, 0.26f), 4, 2));
        playBtn.AddThemeStyleboxOverride("hover", MakePanelStyle(new Color(0.90f, 0.42f, 0.16f), new Color(1f, 0.76f, 0.36f), 4, 2));
        playBtn.Pressed += OnPlayClicked;
        rightVbox.AddChild(playBtn);

        return split;
    }

    private void RefreshServers()
    {
        foreach (var c in _serverListBox.GetChildren()) c.QueueFree();
        _servers = SaveSystem.Instance.LoadServers();
        if (_servers.Count == 0)
        {
            _servers.Add(new ServerInfo
            {
                Id = "official_eu_2x", Name = "IRONFALL Official EU [2x]", Description = "Классический остров 2600x2600, 23 монумента, рейты x2.",
                Category = "official", Region = "EU", GatherScale = 2f, CraftScale = 1f, DbFile = "world_official_eu_2x.db",
            });
        }

        foreach (var s in _servers)
        {
            if (_categoryFilter == "fav" && !s.Favorite) continue;
            if (_categoryFilter is "official" or "community" or "modded" && s.Category != _categoryFilter) continue;

            var row = new PanelContainer();
            row.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.12f, 0.14f, 0.18f, 0.92f), new Color(0.28f, 0.31f, 0.36f)));
            var h = new HBoxContainer();
            h.AddThemeConstantOverride("separation", 10);
            row.AddChild(h);

            var infoBtn = new Button
            {
                Text = $"{s.Name}   [{s.Region} | {s.Mode} | x{s.GatherScale:0.#}]   {s.MapSize}m",
                Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 42),
            };
            infoBtn.Pressed += () => SelectServer(s);
            h.AddChild(infoBtn);

            var favBtn = new Button { Text = s.Favorite ? "★" : "☆", CustomMinimumSize = new Vector2(42, 42) };
            favBtn.Pressed += () =>
            {
                s.Favorite = !s.Favorite;
                SaveSystem.Instance.ToggleFavoriteServer(s.Id, s.Favorite);
                RefreshServers();
            };
            h.AddChild(favBtn);

            _serverListBox.AddChild(row);
        }

        if (_selectedServer == null && _servers.Count > 0)
            SelectServer(_servers.Find(x => x.Id == GameConfig.Instance.Current.SelectedServerId) ?? _servers[0]);
    }

    private void SelectServer(ServerInfo s)
    {
        _selectedServer = s;
        GameConfig.Instance.Current.SelectedServerId = s.Id;
        GameConfig.Instance.Save();
        _serverDetailTitle.Text = s.Name;
        _serverDetailDesc.Text = s.Description;
        _serverDetailMeta.Text = $"Карта: {s.MapName} ({s.MapSize}x{s.MapSize}м)\nМонументов: {s.MonumentCount}\nРежим: {s.Mode} | Вайп: {s.WipeSchedule}\nДобыча: x{s.GatherScale:0.#} | Крафт: x{s.CraftScale:0.#}\nБД мира: {s.DbFile}";
    }

    private void OnPlayClicked()
    {
        var srv = _selectedServer ?? _servers[0];
        string mode = _netModeSelect.Selected switch { 1 => "host", 2 => "join", _ => "solo" };
        int port = int.TryParse(_portEdit.Text, out int p) ? p : NetworkManager.DefaultPort;
        string ip = string.IsNullOrWhiteSpace(_joinIpEdit.Text) ? "127.0.0.1" : _joinIpEdit.Text.Trim();
        ShowLoading($"Подключение к {srv.Name}...");
        PlayRequested?.Invoke(srv, mode, ip, port);
    }

    private Control BuildCharacterTab()
    {
        var h = new HBoxContainer();
        h.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        h.AddThemeConstantOverride("separation", 20);

        // Left: 3D Character SubViewport Preview
        var vpPanel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        vpPanel.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.9f), new Color(0.26f, 0.29f, 0.34f)));
        h.AddChild(vpPanel);

        var svc = new SubViewportContainer { Stretch = true };
        svc.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        vpPanel.AddChild(svc);

        var sv = new SubViewport { OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        svc.AddChild(sv);

        var cam = new Camera3D { Position = new Vector3(0f, 1.1f, 2.5f) };
        sv.AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0f, 1.05f, 2.4f), new Vector3(0f, 0.9f, 0f), Vector3.Up);
        sv.AddChild(new DirectionalLight3D { Rotation = new Vector3(-0.6f, 0.5f, 0f), LightEnergy = 1.5f });

        _charTurntable = new Node3D();
        sv.AddChild(_charTurntable);
        string charPath = "res://assets/models/characters/character (8).glb";
        if (ResourceLoader.Exists(charPath) && ResourceLoader.Load<PackedScene>(charPath)?.Instantiate() is Node3D rig)
            _charTurntable.AddChild(rig);

        // Right: Profile customization
        var right = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.9f), new Color(0.26f, 0.29f, 0.34f)));
        h.AddChild(right);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 12);
        right.AddChild(vb);

        var title = new Label { Text = "Профиль Выжившего" };
        title.AddThemeFontSizeOverride("font_size", 22);
        vb.AddChild(title);

        vb.AddChild(new Label { Text = "Имя игрока:" });
        _playerNameEdit = new LineEdit { Text = GameConfig.Instance.Current.PlayerName };
        vb.AddChild(_playerNameEdit);

        vb.AddChild(new Label { Text = "Стиль персонажа / причёска:" });
        _hairSelect = new OptionButton();
        _hairSelect.AddItem("Стандарт", 0);
        _hairSelect.AddItem("Ирокез", 1);
        _hairSelect.AddItem("Армейский", 2);
        _hairSelect.AddItem("Короткая", 3);
        vb.AddChild(_hairSelect);

        var saveBtn = new Button { Text = "Сохранить профиль", CustomMinimumSize = new Vector2(0, 44) };
        saveBtn.Pressed += () =>
        {
            GameConfig.Instance.Current.PlayerName = string.IsNullOrWhiteSpace(_playerNameEdit.Text) ? "Выживший" : _playerNameEdit.Text.Trim();
            GameConfig.Instance.Current.HairStyle = _hairSelect.GetItemText(_hairSelect.Selected);
            GameConfig.Instance.Save();
            AudioManager.Instance.PlaySfx("craft_done");
        };
        vb.AddChild(saveBtn);

        return h;
    }

    private Control BuildWorkshopTab()
    {
        var h = new HBoxContainer();
        h.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        h.AddThemeConstantOverride("separation", 20);

        var left = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.4f };
        left.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.9f), new Color(0.26f, 0.29f, 0.34f)));
        h.AddChild(left);

        var scroll = new ScrollContainer();
        left.AddChild(scroll);
        _skinListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _skinListBox.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(_skinListBox);

        var right = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.9f), new Color(0.26f, 0.29f, 0.34f)));
        h.AddChild(right);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 10);
        right.AddChild(vb);

        var title = new Label { Text = "Создать скин (Мастерская)" };
        title.AddThemeFontSizeOverride("font_size", 20);
        vb.AddChild(title);

        _skinTitleEdit = new LineEdit { PlaceholderText = "Название скина (напр. Rust Gold AK)" };
        vb.AddChild(_skinTitleEdit);

        _skinTargetSelect = new OptionButton();
        foreach (var id in new[] { "assault_rifle", "lr300", "mp5", "bolt_sniper", "pump_shotgun", "revolver", "metal_facemask", "metal_chestplate" })
            _skinTargetSelect.AddItem(id);
        vb.AddChild(_skinTargetSelect);

        vb.AddChild(new Label { Text = "Основной цвет:" });
        _skinPrimCol = new ColorPickerButton { Color = new Color(0.25f, 0.28f, 0.33f), CustomMinimumSize = new Vector2(0, 36) };
        vb.AddChild(_skinPrimCol);

        vb.AddChild(new Label { Text = "Акцентный цвет:" });
        _skinSecCol = new ColorPickerButton { Color = new Color(0.88f, 0.45f, 0.12f), CustomMinimumSize = new Vector2(0, 36) };
        vb.AddChild(_skinSecCol);

        var createBtn = new Button { Text = "Опубликовать в Мастерскую", CustomMinimumSize = new Vector2(0, 44) };
        createBtn.Pressed += () =>
        {
            string name = string.IsNullOrWhiteSpace(_skinTitleEdit.Text) ? "Custom Finish" : _skinTitleEdit.Text.Trim();
            string tgt = _skinTargetSelect.GetItemText(_skinTargetSelect.Selected);
            SaveSystem.Instance.SaveCustomSkin(new WorkshopSkinDef
            {
                Id = $"skin_{Guid.NewGuid():N}"[..12],
                Name = name,
                Author = GameConfig.Instance.Current.PlayerName,
                Description = "Пользовательский скин Мастерской",
                Finish = new SkinFinishConfig
                {
                    TargetId = tgt,
                    Category = "weapon",
                    PrimaryColor = "#" + _skinPrimCol.Color.ToHtml(false),
                    SecondaryColor = "#" + _skinSecCol.Color.ToHtml(false),
                    AccentColor = "#" + _skinSecCol.Color.ToHtml(false),
                    Metalness = 0.65f,
                    Roughness = 0.35f,
                },
            });
            _skinTitleEdit.Text = "";
            RefreshWorkshopSkins();
            AudioManager.Instance.PlaySfx("craft_done");
        };
        vb.AddChild(createBtn);

        return h;
    }

    private void RefreshWorkshopSkins()
    {
        foreach (var c in _skinListBox.GetChildren()) c.QueueFree();
        foreach (var sk in SaveSystem.Instance.LoadWorkshopSkins())
        {
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.12f, 0.14f, 0.17f), Color.FromHtml(sk.Finish.SecondaryColor)));
            var lbl = new Label { Text = $"{sk.Name}  —  [{sk.Finish.TargetId}]  от {sk.Author}  (♥ {sk.Likes})" };
            card.AddChild(lbl);
            _skinListBox.AddChild(card);
        }
    }

    private Control BuildSettingsTab()
    {
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        panel.AddThemeStyleboxOverride("panel", MakePanelStyle(new Color(0.08f, 0.09f, 0.11f, 0.92f), new Color(0.28f, 0.31f, 0.36f)));

        var scroll = new ScrollContainer();
        panel.AddChild(scroll);

        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 12);
        scroll.AddChild(grid);

        HSlider AddSlider(string label, float min, float max, float step)
        {
            grid.AddChild(new Label { Text = label });
            var sl = new HSlider { MinValue = min, MaxValue = max, Step = step, CustomMinimumSize = new Vector2(280, 26) };
            grid.AddChild(sl);
            return sl;
        }

        _masterSlider = AddSlider("Общая громкость:", 0f, 1.2f, 0.05f);
        _musicSlider = AddSlider("Музыка меню:", 0f, 1.2f, 0.05f);
        _sfxSlider = AddSlider("Эффекты (SFX):", 0f, 1.2f, 0.05f);
        _ambSlider = AddSlider("Атмосфера / Погода:", 0f, 1.2f, 0.05f);
        _fovSlider = AddSlider("Угол обзора (FOV):", 60f, 105f, 1f);
        _sensSlider = AddSlider("Чувствительность мыши:", 0.0005f, 0.008f, 0.0002f);
        _drawDistSlider = AddSlider("Дальность прорисовки (м):", 220f, 950f, 20f);

        grid.AddChild(new Label { Text = "Режим экрана:" });
        _dispModeOpt = new OptionButton();
        _dispModeOpt.AddItem("Оконный", 0);
        _dispModeOpt.AddItem("Полноэкранный", 1);
        _dispModeOpt.AddItem("Без рамок", 2);
        grid.AddChild(_dispModeOpt);

        grid.AddChild(new Label { Text = "Плотность травы:" });
        _grassOpt = new OptionButton();
        _grassOpt.AddItem("Выкл", 0);
        _grassOpt.AddItem("Средняя", 1);
        _grassOpt.AddItem("Высокая", 2);
        grid.AddChild(_grassOpt);

        grid.AddChild(new Label { Text = "Форма прицела:" });
        _crossShapeOpt = new OptionButton();
        _crossShapeOpt.AddItem("cross_dot", 0);
        _crossShapeOpt.AddItem("dot", 1);
        _crossShapeOpt.AddItem("circle", 2);
        grid.AddChild(_crossShapeOpt);

        grid.AddChild(new Label { Text = "Вертикальная синхронизация (VSync):" });
        _vsyncCheck = new CheckBox();
        grid.AddChild(_vsyncCheck);

        grid.AddChild(new Label { Text = "Показывать FPS:" });
        _fpsCheck = new CheckBox();
        grid.AddChild(_fpsCheck);

        var applyBtn = new Button { Text = "Применить и сохранить настройки", CustomMinimumSize = new Vector2(260, 44) };
        applyBtn.Pressed += SaveSettingsFromUi;
        grid.AddChild(applyBtn);

        return panel;
    }

    private void LoadSettingsIntoUi()
    {
        var c = GameConfig.Instance.Current;
        _masterSlider.Value = c.MasterVolume;
        _musicSlider.Value = c.MusicVolume;
        _sfxSlider.Value = c.SfxVolume;
        _ambSlider.Value = c.AmbientVolume;
        _fovSlider.Value = c.Fov;
        _sensSlider.Value = c.MouseSensitivity;
        _drawDistSlider.Value = c.DrawDistance;
        _dispModeOpt.Selected = c.DisplayMode == "fullscreen" ? 1 : c.DisplayMode == "borderless" ? 2 : 0;
        _grassOpt.Selected = Math.Clamp(c.GrassDensity, 0, 2);
        _crossShapeOpt.Selected = c.CrosshairShape == "dot" ? 1 : c.CrosshairShape == "circle" ? 2 : 0;
        _vsyncCheck.ButtonPressed = c.VSync;
        _fpsCheck.ButtonPressed = c.ShowFps;
    }

    private void SaveSettingsFromUi()
    {
        var c = GameConfig.Instance.Current;
        c.MasterVolume = (float)_masterSlider.Value;
        c.MusicVolume = (float)_musicSlider.Value;
        c.SfxVolume = (float)_sfxSlider.Value;
        c.AmbientVolume = (float)_ambSlider.Value;
        c.Fov = (float)_fovSlider.Value;
        c.MouseSensitivity = (float)_sensSlider.Value;
        c.DrawDistance = (int)_drawDistSlider.Value;
        c.DisplayMode = _dispModeOpt.Selected == 1 ? "fullscreen" : _dispModeOpt.Selected == 2 ? "borderless" : "windowed";
        c.GrassDensity = _grassOpt.Selected;
        c.CrosshairShape = _crossShapeOpt.GetItemText(_crossShapeOpt.Selected);
        c.VSync = _vsyncCheck.ButtonPressed;
        c.ShowFps = _fpsCheck.ButtonPressed;
        GameConfig.Instance.Save();
        GameConfig.Instance.Apply();
        AudioManager.Instance.PlaySfx("craft_done");
    }
}
