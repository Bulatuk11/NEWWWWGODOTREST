using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Animals;
using IronfallGodot.Audio;
using IronfallGodot.Building;
using IronfallGodot.Core;
using IronfallGodot.Crafting;
using IronfallGodot.Inventory;
using IronfallGodot.Npc;
using IronfallGodot.Player;
using IronfallGodot.Save;
using IronfallGodot.Vehicles;
using IronfallGodot.Weapons;

namespace IronfallGodot.World;

public partial class WorldSession : Node3D
{
    public ServerInfo ActiveServer { get; private set; } = new() { Id = "official_eu_2x", Name = "Official EU 2x", GatherScale = 2f, CraftScale = 1f, DbFile = "world_official_eu_2x.db" };

    public TerrainChunkStreamer Terrain { get; private set; } = null!;
    public WaterSystem Water { get; private set; } = null!;
    public GrassSystem Grass { get; private set; } = null!;
    public WeatherDayNight Weather { get; private set; } = null!;
    public ResourceNodeManager Resources { get; private set; } = null!;
    public MonumentManager Monuments { get; private set; } = null!;
    public WorldEventManager Events { get; private set; } = null!;
    public BuildingManager Building { get; private set; } = null!;
    public ProcessingStationManager Stations { get; private set; } = null!;
    public NpcManager Npcs { get; private set; } = null!;
    public WildlifeManager Wildlife { get; private set; } = null!;
    public VehicleManager Vehicles { get; private set; } = null!;
    public PlayerController Player { get; private set; } = null!;
    public WeaponController Weapons { get; private set; } = null!;
    public CraftingManager Crafting { get; private set; } = null!;

    public readonly List<SleepingBagInfo> SleepingBags = new();
    public readonly List<DeadCorpseState> Corpses = new();
    public ClanInfo? PlayerClan { get; set; }

    private readonly Dictionary<long, Node3D> _remoteAvatars = new();
    private readonly Random _rng = new();
    private float _autoSaveTimer;
    private float _ambientTimer;
    private string _lastPrompt = "";
    private bool _sessionStarted;

    public override void _Ready()
    {
        Terrain = GetNode<TerrainChunkStreamer>("TerrainChunkStreamer");
        Water = GetNode<WaterSystem>("WaterSystem");
        Grass = GetNode<GrassSystem>("GrassSystem");
        Weather = GetNode<WeatherDayNight>("WeatherDayNight");
        Resources = GetNode<ResourceNodeManager>("ResourceNodeManager");
        Monuments = GetNode<MonumentManager>("MonumentManager");
        Events = GetNode<WorldEventManager>("WorldEventManager");
        Building = GetNode<BuildingManager>("BuildingManager");
        Stations = GetNode<ProcessingStationManager>("ProcessingStationManager");
        Npcs = GetNode<NpcManager>("NpcManager");
        Wildlife = GetNode<WildlifeManager>("WildlifeManager");
        Vehicles = GetNode<VehicleManager>("VehicleManager");
        Player = GetNode<PlayerController>("PlayerController");
        Weapons = Player.GetNode<WeaponController>("WeaponController");
        Crafting = Player.GetNode<CraftingManager>("CraftingManager");

        Weapons.OnHitImpact += HandleHitImpact;
        Weapons.OnMeleeHitResource += HandleMeleeHitResource;
        EventBus.Instance.PlayerStatusChanged += HandlePlayerStatusChanged;
        NetworkManager.Instance.RemoteStructurePlaced += HandleRemoteStructurePlaced;

        GetNode<IronfallGodot.UI.GameHudAndMenus>("GameHudAndMenus").BindToWorldSession();
    }

    public void StartSession(ServerInfo server, string netMode = "solo", string joinIp = "127.0.0.1", int port = NetworkManager.DefaultPort)
    {
        ActiveServer = server;
        SaveSystem.Instance.SelectWorldDatabase(server.DbFile);
        WorldNoise.InitWorldSeed(GameData.Instance.DefaultWorldSeed);

        if (netMode == "host") NetworkManager.Instance.HostServer(port, server.MaxPlayers);
        else if (netMode == "join") NetworkManager.Instance.JoinServer(joinIp, port);
        else NetworkManager.Instance.StartSingleplayer();

        // Build terrain chunks so spawn collider is ready immediately
        Terrain.BuildChunksBatch(144);

        bool loaded = SaveSystem.Instance.LoadWorldState(Player, Crafting, s =>
        {
            Building.AddOrUpdateStructure(s);
            EnsureDeployableLinks(s);
        }, SleepingBags);

        if (!loaded)
        {
            Vector3 spawn = WorldNoise.GetSpawnPoint(_rng.Next(0, 6));
            Player.TeleportTo(spawn);
            Player.Inventory.GiveStarterKit();
            Player.Vitals.ResetOnRespawn();
        }
        else
        {
            // Ensure player is above terrain on load
            float minY = WorldNoise.GetTerrainHeight(Player.GlobalPosition.X, Player.GlobalPosition.Z) + 0.3f;
            if (Player.GlobalPosition.Y < minY)
                Player.TeleportTo(new Vector3(Player.GlobalPosition.X, minY, Player.GlobalPosition.Z));
            Player.Viewmodel.SetHeldItem(Player.Inventory.GetActiveHotbarStack());
        }

        Terrain.EnsureChunkCollisionAround(Player.GlobalPosition, 340f);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _sessionStarted = true;
        EventBus.Instance.EmitNotification($"Добро пожаловать на {server.Name}", $"Рейты: x{server.GatherScale:0.#} | Выживайте и стройте базу", "info");
    }

    private void EnsureDeployableLinks(StructureState s)
    {
        if (s.Type == "sleeping_bag" && !SleepingBags.Exists(b => b.Id == s.Id))
        {
            SleepingBags.Add(new SleepingBagInfo { Id = s.Id, Name = "Спальный мешок", OwnerId = s.OwnerId, X = s.X, Y = s.Y, Z = s.Z });
        }
        else if (s.Type == "wood_chest" && !Monuments.Containers.ContainsKey($"chest_{s.Id}"))
        {
            Monuments.Containers[$"chest_{s.Id}"] = new ContainerState
            {
                Id = $"chest_{s.Id}",
                Type = "wood_chest",
                StructureId = s.Id,
                X = s.X, Y = s.Y, Z = s.Z, RotY = s.RotY,
                Items = new List<ItemStack?>(new ItemStack?[18]),
            };
        }
        else if (s.Type is "campfire" or "furnace" or "refinery" or "research_table")
        {
            Stations.GetOrCreate(s.Id, s.Type);
        }
    }

    public override void _Process(double delta)
    {
        if (!_sessionStarted) return;
        float dt = (float)delta;
        double nowSec = Time.GetTicksMsec() / 1000.0;

        if (!Terrain.InitialBuildComplete)
            Terrain.BuildChunksBatch(6);

        Vector3 pPos = Player.GlobalPosition;
        Terrain.UpdateVisibility(pPos, GameConfig.Instance.Current.DrawDistance);
        Weather.UpdateCycle(dt, pPos);
        Grass.UpdateAround(pPos, Weather.WindStrength, Weather.WindAngle);
        Resources.UpdateActiveColliders(pPos, nowSec);
        Monuments.UpdateVisibility(pPos, GameConfig.Instance.Current.DrawDistance, nowSec);

        // Sync newly placed deployables (sleeping bags / chests / stations)
        foreach (var s in Building.Structures.Values)
            EnsureDeployableLinks(s);

        float fireWarmth = Stations.GetCampfireWarmthNear(pPos, Building.Structures);
        Player.Vitals.TickVitals(dt, pPos, Player.HeadUnderWater, Weather.TimeOfDay, Player.Inventory, fireWarmth);

        _ambientTimer += dt;
        if (_ambientTimer >= 0.5f)
        {
            _ambientTimer = 0f;
            AudioManager.Instance.UpdateAmbient(WorldNoise.GetBiome(pPos.X, pPos.Z), Weather.CurrentWeather, false);
        }

        UpdateRemotePlayers(dt);
        UpdateInteraction(nowSec);

        _autoSaveTimer += dt;
        if (_autoSaveTimer >= 30f)
        {
            _autoSaveTimer = 0f;
            SaveNow();
        }
    }

    public void SaveNow()
    {
        if (!_sessionStarted) return;
        SaveSystem.Instance.SaveWorldState(Player, Crafting, Building.Structures.Values, SleepingBags);
    }

    private void UpdateRemotePlayers(float dt)
    {
        foreach (var kv in NetworkManager.Instance.RemotePlayers)
        {
            long peerId = kv.Key;
            var rp = kv.Value;
            if (!_remoteAvatars.TryGetValue(peerId, out var avatar))
            {
                string charPath = "res://assets/models/characters/character (9).glb";
                avatar = ResourceLoader.Exists(charPath)
                    ? ResourceLoader.Load<PackedScene>(charPath)?.Instantiate() as Node3D ?? new Node3D()
                    : new Node3D();
                avatar.Name = $"RemotePlayer_{peerId}";
                AddChild(avatar);
                _remoteAvatars[peerId] = avatar;
            }
            avatar.GlobalPosition = avatar.GlobalPosition.Lerp(rp.Position, Math.Clamp(dt * 12f, 0f, 1f));
            avatar.Rotation = new Vector3(0f, rp.Yaw + MathF.PI, 0f);
            avatar.Scale = new Vector3(1f, rp.Crouching ? 0.72f : 1f, 1f);
        }
        var stale = new List<long>();
        foreach (var id in _remoteAvatars.Keys)
            if (!NetworkManager.Instance.RemotePlayers.ContainsKey(id)) stale.Add(id);
        foreach (var id in stale)
        {
            _remoteAvatars[id].QueueFree();
            _remoteAvatars.Remove(id);
        }
    }

    private void UpdateInteraction(double nowSec)
    {
        if (Player.ControlsLocked || Player.Vitals.Status != "alive")
        {
            SetPrompt("");
            return;
        }

        // Check hammer context
        var activeDef = Player.Inventory.GetActiveItemDef();
        string prompt = "";
        Action? interactAction = null;

        if (Player.InteractRay.IsColliding())
        {
            var col = Player.InteractRay.GetCollider() as Node;
            if (col != null)
            {
                if (col.HasMeta("drop_id"))
                {
                    string id = col.GetMeta("drop_id").AsString();
                    if (Monuments.Drops.TryGetValue(id, out var d))
                    {
                        var def = GameData.Instance.GetItem(d.Stack.ItemId);
                        prompt = $"[E] Подобрать {def?.Name ?? d.Stack.ItemId} x{d.Stack.Qty}";
                        interactAction = () =>
                        {
                            Player.Inventory.AddItemStack(d.Stack);
                            Monuments.RemoveDrop(id);
                            AudioManager.Instance.PlaySfx("pickup");
                        };
                    }
                }
                else if (col.HasMeta("container_id"))
                {
                    string id = col.GetMeta("container_id").AsString();
                    if (Monuments.Containers.TryGetValue(id, out var c) && c.Type != "barrel")
                    {
                        double rem = c.LockedUntil - nowSec;
                        prompt = rem > 0
                            ? $"Ящик заблокирован ({Math.Ceiling(rem)} сек)"
                            : $"[E] Открыть: {GetContainerTitle(c)}";
                        interactAction = () =>
                        {
                            if (c.LockedUntil > nowSec)
                            {
                                EventBus.Instance.EmitNotification("Заблокировано", $"Осталось {Math.Ceiling(c.LockedUntil - nowSec)} сек.", "warn");
                                return;
                            }
                            AudioManager.Instance.PlaySfx("chest_open");
                            EventBus.Instance.EmitContainerOpened(c);
                        };
                    }
                }
                else if (col.HasMeta("interactable_id"))
                {
                    string id = col.GetMeta("interactable_id").AsString();
                    if (Monuments.Interactables.TryGetValue(id, out var it))
                    {
                        if (it.Kind == "recycler")
                        {
                            prompt = "[E] Переработчик (Recycler)";
                            interactAction = () =>
                            {
                                EventBus.Instance.EmitStationOpened(new StructureState { Id = it.Id, Type = "recycler" });
                            };
                        }
                        else if (it.Kind == "keycard_door")
                        {
                            string cardName = it.CardTier == "red" ? "Красная ключ-карта" : it.CardTier == "blue" ? "Синяя ключ-карта" : "Зелёная ключ-карта";
                            prompt = it.IsOpen ? "Дверь монумента открыта" : $"[E] Приложить: {cardName}";
                            interactAction = () => TryUseKeycardDoor(it);
                        }
                    }
                }
                else if (col.HasMeta("npc_id"))
                {
                    string id = col.GetMeta("npc_id").AsString();
                    if (Npcs.Units.TryGetValue(id, out var u) && u.Role == "trader")
                    {
                        prompt = "[E] Торговать с торговцем";
                        interactAction = () => EventBus.Instance.EmitTraderOpened();
                    }
                }
                else if (col.HasMeta("vehicle_id"))
                {
                    string id = col.GetMeta("vehicle_id").AsString();
                    if (Vehicles.Vehicles.TryGetValue(id, out var v))
                    {
                        prompt = v.Type == "car" ? "[E] Сесть в автомобиль" : "[E] Сесть в лодку";
                        interactAction = () => Vehicles.TryToggleMount(id);
                    }
                }
                else if (col.HasMeta("structure_id"))
                {
                    string id = col.GetMeta("structure_id").AsString();
                    if (Building.Structures.TryGetValue(id, out var s))
                    {
                        if (activeDef?.Id == "hammer")
                        {
                            string? next = BuildingTierUtil.GetNextTier(s.Tier);
                            string nextLabel = next != null ? GameData.Instance.TierLabels.GetValueOrDefault(next, next) : "Макс.";
                            prompt = $"[ЛКМ] Улучшить ({nextLabel}) | [ПКМ] Меню киянки ({s.Hp:0}/{s.MaxHp:0} HP)";
                            if (Input.IsActionJustPressed("fire"))
                                Building.TryUpgradeStructure(s.Id);
                        }
                        else if (s.Type is "door" or "double_door" or "hatch" or "shutter")
                        {
                            prompt = s.IsLocked ? "[E] Ввести код (заперто)" : s.IsOpen ? "[E] Закрыть" : "[E] Открыть";
                            interactAction = () => Building.ToggleDoorOrHatch(s.Id, "local_player");
                        }
                        else if (s.Type == "wood_chest")
                        {
                            prompt = "[E] Открыть деревянный ящик";
                            interactAction = () =>
                            {
                                if (Monuments.Containers.TryGetValue($"chest_{s.Id}", out var chest))
                                {
                                    AudioManager.Instance.PlaySfx("chest_open");
                                    EventBus.Instance.EmitContainerOpened(chest);
                                }
                            };
                        }
                        else if (s.Type is "campfire" or "furnace" or "refinery" or "research_table")
                        {
                            string label = GameData.Instance.BuildingConfig.GetValueOrDefault(s.Type)?.Label ?? s.Type;
                            prompt = $"[E] Открыть: {label}";
                            interactAction = () => EventBus.Instance.EmitStationOpened(s);
                        }
                        else if (s.Type == "tool_cupboard")
                        {
                            bool auth = s.AuthorizedIds.Contains("local_player");
                            prompt = auth ? "[E] Шкаф с инструментами (Авторизован)" : "[E] Авторизоваться в шкафу (TC)";
                            interactAction = () =>
                            {
                                if (!s.AuthorizedIds.Contains("local_player"))
                                {
                                    s.AuthorizedIds.Add("local_player");
                                    EventBus.Instance.EmitNotification("TC Авторизация", "Вы авторизованы в шкафу с инструментами.", "success");
                                }
                                else
                                {
                                    EventBus.Instance.EmitNotification("Шкаф (TC)", $"Прочность: {s.Hp:0}/{s.MaxHp:0} | Защита радиуса {GameConstants.TcAuthRadius}м активна.", "info");
                                }
                            };
                        }
                        else if (s.Type == "sleeping_bag")
                        {
                            prompt = "[E] Спальный мешок (точка возрождения)";
                            interactAction = () => EventBus.Instance.EmitNotification("Спальный мешок", "Точка возрождения активна (выбор на экране смерти).", "info");
                        }
                    }
                }
            }
        }

        // Fallback: nearby hemp pickup
        if (interactAction == null)
        {
            var hemp = Resources.FindNearestHemp(Player.GlobalPosition, 2.5f);
            if (hemp != null)
            {
                prompt = "[E] Собрать коноплю (+Ткань)";
                interactAction = () =>
                {
                    var res = Resources.DamageNode(hemp.Id, null, new Vector3(hemp.X, hemp.Y, hemp.Z), nowSec, ActiveServer.GatherScale);
                    if (res.Qty > 0)
                    {
                        Player.Inventory.AddItem(res.ItemId, res.Qty);
                        AudioManager.Instance.PlaySfx("gather_plant");
                        EventBus.Instance.EmitNotification("Собрано", $"Ткань x{res.Qty}", "info");
                    }
                };
            }
        }

        SetPrompt(prompt);
        if (interactAction != null && Input.IsActionJustPressed("interact"))
            interactAction();
    }

    private void TryUseKeycardDoor(WorldInteractableState it)
    {
        if (it.IsOpen) return;
        string neededId = it.CardTier switch
        {
            "red" => "keycard_red",
            "blue" => "keycard_blue",
            _ => "keycard_green",
        };
        if (!Player.Inventory.ConsumeItem(neededId, 1))
        {
            EventBus.Instance.EmitNotification("Нужна ключ-карта", $"Требуется: {GameData.Instance.GetItem(neededId)?.Name ?? neededId}", "warn");
            return;
        }
        it.IsOpen = true;
        AudioManager.Instance.PlaySfx("code_lock");
        EventBus.Instance.EmitNotification("Доступ разрешён", $"Дверь {it.MonumentId} открыта!", "success");
        if (it.MonumentId.Contains("oil_rig"))
            Events.ActivateOilRigEvent();
    }

    private void SetPrompt(string text)
    {
        if (text != _lastPrompt)
        {
            _lastPrompt = text;
            EventBus.Instance.EmitInteractionPrompt(text);
        }
    }

    private void HandleHitImpact(Vector3 point, Vector3 normal, Node? collider, float playerDmg, float structDmg, bool isExplosive)
    {
        double nowSec = Time.GetTicksMsec() / 1000.0;

        if (isExplosive)
        {
            // Splash damage against structures, NPCs, wildlife, and barrels
            foreach (var s in new List<StructureState>(Building.Structures.Values))
            {
                float d = point.DistanceTo(new Vector3(s.X, s.Y, s.Z));
                if (d < 5.5f) Building.DamageStructure(s.Id, structDmg * (1f - d / 6.5f));
            }
            foreach (var u in new List<NpcUnit>(Npcs.Units.Values))
            {
                if (!u.Alive) continue;
                float d = point.DistanceTo(u.Body.GlobalPosition);
                if (d < 6.5f) Npcs.DamageNpc(u.Id, playerDmg * (1f - d / 7.5f), nowSec);
            }
            foreach (var a in new List<WildlifeUnit>(Wildlife.Animals.Values))
            {
                if (!a.Alive) continue;
                float d = point.DistanceTo(a.Body.GlobalPosition);
                if (d < 6.5f) Wildlife.DamageAnimal(a.Id, playerDmg * (1f - d / 7.5f), nowSec);
            }
            return;
        }

        if (collider == null) return;
        if (collider.HasMeta("npc_id"))
        {
            Npcs.DamageNpc(collider.GetMeta("npc_id").AsString(), playerDmg, nowSec);
        }
        else if (collider.HasMeta("animal_id"))
        {
            Wildlife.DamageAnimal(collider.GetMeta("animal_id").AsString(), playerDmg, nowSec);
        }
        else if (collider.HasMeta("structure_id"))
        {
            Building.DamageStructure(collider.GetMeta("structure_id").AsString(), structDmg);
            AudioManager.Instance.PlaySfx("hit_marker", 0.08f, -4f);
        }
        else if (collider.HasMeta("container_id"))
        {
            string cid = collider.GetMeta("container_id").AsString();
            if (Monuments.Containers.TryGetValue(cid, out var c) && c.Type == "barrel")
            {
                Monuments.DamageBarrel(cid, MathF.Max(15f, playerDmg), nowSec);
                EventBus.Instance.EmitHitmarker(c.BarrelHp <= 0f);
            }
        }
        else if (collider.Name.ToString().Contains("PatrolHelicopter") || collider.GetParent()?.Name.ToString().Contains("PatrolHelicopter") == true)
        {
            Events.DamagePatrolHeli(playerDmg);
            EventBus.Instance.EmitHitmarker(false);
        }
    }

    private void HandleMeleeHitResource(string nodeId, Vector3 hitPos, ItemDef tool)
    {
        double nowSec = Time.GetTicksMsec() / 1000.0;
        var res = Resources.DamageNode(nodeId, tool, hitPos, nowSec, ActiveServer.GatherScale);
        if (res.Qty <= 0) return;

        Player.Inventory.AddItem(res.ItemId, res.Qty);
        string itemName = GameData.Instance.GetItem(res.ItemId)?.Name ?? res.ItemId;
        EventBus.Instance.EmitNotification(res.WeakspotHit ? "Крит-зона X!" : "Добыча", $"+{res.Qty} {itemName}", res.WeakspotHit ? "success" : "info");

        if (res.ItemId == "wood")
        {
            AudioManager.Instance.PlaySfx(res.Destroyed ? "tree_fall" : "chop_wood");
            if (res.Destroyed)
            {
                Player.Vitals.TreesChopped++;
                Player.Vitals.TryUnlockAchievement("first_tree");
                Player.Vitals.GrantXp(14);
            }
        }
        else
        {
            AudioManager.Instance.PlaySfx(res.ItemId == "stone" ? "mine_stone" : "mine_ore");
            if (res.Destroyed)
            {
                Player.Vitals.OresMined++;
                Player.Vitals.TryUnlockAchievement("first_ore");
                Player.Vitals.GrantXp(18);
            }
        }
    }

    private void HandlePlayerStatusChanged(string status)
    {
        if (status == "dead")
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            Player.Vitals.LastDeathPos = Player.GlobalPosition;
            var dropped = Player.Inventory.DumpAllItems();
            if (dropped.Count > 0)
            {
                var c = new ContainerState
                {
                    Id = $"corpse_{Guid.NewGuid():N}"[..12],
                    Type = "loot_bag",
                    Label = $"Труп: {GameConfig.Instance.Current.PlayerName}",
                    X = Player.GlobalPosition.X,
                    Y = Player.GlobalPosition.Y,
                    Z = Player.GlobalPosition.Z,
                    Items = dropped.ConvertAll<ItemStack?>(x => x),
                };
                Monuments.AddContainer(c);
                Corpses.Add(new DeadCorpseState
                {
                    Id = c.Id, PlayerId = "local_player", PlayerName = GameConfig.Instance.Current.PlayerName,
                    X = c.X, Y = c.Y, Z = c.Z, ContainerId = c.Id,
                });
            }
            SaveNow();
        }
    }

    public void RespawnPlayer(string? bagId)
    {
        Vector3 spawn = WorldNoise.GetSpawnPoint(_rng.Next(0, 6));
        if (!string.IsNullOrEmpty(bagId))
        {
            var bag = SleepingBags.Find(b => b.Id == bagId);
            if (bag != null)
            {
                spawn = new Vector3(bag.X, bag.Y + 0.6f, bag.Z);
                bag.LastUsedAt = Time.GetTicksMsec() / 1000.0;
            }
        }
        Player.TeleportTo(spawn);
        Player.Inventory.GiveStarterKit();
        Player.Vitals.ResetOnRespawn();
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void HandleRemoteStructurePlaced(string id, string type, float x, float y, float z, float rotY)
    {
        Building.AddOrUpdateStructure(new StructureState
        {
            Id = id, Type = type, Tier = "twig",
            X = x, Y = y, Z = z, RotY = rotY,
            Hp = 50f, MaxHp = 50f, OwnerId = "remote",
        });
    }

    public void DropInventoryItem(string zone, int idx)
    {
        var st = Player.Inventory.GetSlot(zone, idx);
        if (st == null) return;
        Player.Inventory.SetSlot(zone, idx, null);
        EventBus.Instance.EmitInventoryChanged();
        Vector3 pos = Player.GlobalPosition + (-Player.Transform.Basis.Z * 1.4f) + Vector3.Up * 0.4f;
        Monuments.SpawnWorldDrop(st, pos);
        AudioManager.Instance.PlaySfx("drop");
    }

    public string ExecuteConsoleCommand(string raw)
    {
        string[] parts = raw.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "";
        string cmd = parts[0].ToLowerInvariant();
        switch (cmd)
        {
            case "help":
                return "Команды: give <id> [qty], tp <x> <z>, time <0..1>, weather <clear|rain|storm|fog|snow>, god, noclip, heal, airdrop, heli, save, wipe";
            case "give" when parts.Length >= 2:
                string id = parts[1];
                int qty = parts.Length >= 3 && int.TryParse(parts[2], out int q) ? Math.Max(1, q) : 1;
                if (GameData.Instance.GetItem(id) == null) return $"Неизвестный предмет: {id}";
                Player.Inventory.AddItem(id, qty);
                return $"Выдано: {id} x{qty}";
            case "tp" when parts.Length >= 3 && float.TryParse(parts[1], out float tx) && float.TryParse(parts[2], out float tz):
                float ty = MathF.Max(1f, WorldNoise.GetTerrainHeight(tx, tz)) + 1f;
                Player.TeleportTo(new Vector3(tx, ty, tz));
                return $"Телепорт в ({tx:0}, {ty:0}, {tz:0})";
            case "time" when parts.Length >= 2 && float.TryParse(parts[1], out float tod):
                Weather.TimeOfDay = Math.Clamp(tod, 0f, 1f);
                return $"Время суток: {Weather.TimeOfDay:0.00}";
            case "weather" when parts.Length >= 2:
                Weather.SetWeather(parts[1]);
                return $"Погода: {parts[1]}";
            case "god":
                Player.GodMode = !Player.GodMode;
                return $"GodMode: {(Player.GodMode ? "ON" : "OFF")}";
            case "noclip":
                Player.NoclipMode = !Player.NoclipMode;
                return $"Noclip: {(Player.NoclipMode ? "ON" : "OFF")}";
            case "heal":
                Player.Vitals.Hp = Player.Vitals.MaxHp;
                Player.Vitals.Hunger = GameConstants.MaxHunger;
                Player.Vitals.Thirst = GameConstants.MaxThirst;
                Player.Vitals.Radiation = 0f;
                Player.Vitals.Bleeding = 0f;
                EventBus.Instance.EmitVitalsChanged();
                return "Показатели восстановлены.";
            case "airdrop":
                Events.TriggerAirDrop(Player.GlobalPosition + new Vector3(35f, 0f, 35f));
                return "AirDrop вызван!";
            case "heli":
                Events.TriggerPatrolHeli();
                return "Патрульный вертолёт вызван!";
            case "save":
                SaveNow();
                return "Мир сохранён в SQLite.";
            case "wipe":
                SaveSystem.Instance.WipeActiveWorld();
                return "База мира очищена (Wipe).";
            default:
                return $"Неизвестная команда: {cmd}. Введите help.";
        }
    }

    private static string GetContainerTitle(ContainerState c) => c.Type switch
    {
        "crate_elite" => "Элитный ящик",
        "crate_military" => "Военный ящик",
        "crate_medical" => "Мед-ящик",
        "crate_component" => "Ящик с компонентами",
        "airdrop" => "AirDrop груз",
        "loot_bag" => c.Label ?? "Рюкзак с лутом",
        _ => "Деревянный ящик",
    };
}
