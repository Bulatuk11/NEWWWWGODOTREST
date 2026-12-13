using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using IronfallGodot.Core;
using IronfallGodot.Crafting;
using IronfallGodot.Inventory;
using IronfallGodot.Player;
using FileAccess = Godot.FileAccess;

namespace IronfallGodot.Save;

public partial class SaveSystem : Node
{
    public static SaveSystem Instance { get; private set; } = null!;

    private string _userDataDir = "";
    private string _metaDbPath = "";
    private string _activeWorldDbPath = "";

    public override void _EnterTree()
    {
        Instance = this;
        _userDataDir = ProjectSettings.GlobalizePath("user://data");
        Directory.CreateDirectory(_userDataDir);
        SeedBundledDatabases();
        _metaDbPath = Path.Combine(_userDataDir, "ironfall.db");
        _activeWorldDbPath = Path.Combine(_userDataDir, "world_official_eu_2x.db");
    }

    private void SeedBundledDatabases()
    {
        string[] bundled =
        {
            "ironfall.db",
            "world_official_eu_2x.db",
            "world_community_solo_duo.db",
            "world_modded_3x_arena.db",
            "world_modded_5x_raid.db",
        };
        foreach (var file in bundled)
        {
            string dst = Path.Combine(_userDataDir, file);
            if (File.Exists(dst)) continue;
            string res = $"res://data/{file}";
            if (!FileAccess.FileExists(res)) continue;
            using var f = FileAccess.Open(res, FileAccess.ModeFlags.Read);
            if (f == null) continue;
            byte[] bytes = f.GetBuffer((long)f.GetLength());
            File.WriteAllBytes(dst, bytes);
        }
    }

    public List<ServerInfo> LoadServers()
    {
        var list = new List<ServerInfo>();
        if (!File.Exists(_metaDbPath)) return list;

        using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
        conn.Open();
        var favs = new HashSet<string>();
        using (var fc = conn.CreateCommand())
        {
            fc.CommandText = "SELECT server_id FROM server_favorites WHERE token = 'local_player'";
            using var fr = fc.ExecuteReader();
            while (fr.Read()) favs.Add(fr.GetString(0));
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, description, category, region, map_name, map_size, wipe_schedule, last_wipe_at, max_players, gather_scale, craft_scale, status, db_file, wipe_id, mode FROM servers";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            string id = r.GetString(0);
            list.Add(new ServerInfo
            {
                Id = id,
                Name = r.GetString(1),
                Description = r.GetString(2),
                Category = r.GetString(3),
                Region = r.GetString(4),
                MapName = r.GetString(5),
                MapSize = r.GetInt32(6),
                WipeSchedule = r.GetString(7),
                LastWipeAt = r.GetInt64(8),
                MaxPlayers = r.GetInt32(9),
                GatherScale = r.GetFloat(10),
                CraftScale = r.GetFloat(11),
                Status = r.GetString(12),
                DbFile = r.IsDBNull(13) ? "world_official_eu_2x.db" : r.GetString(13),
                WipeId = r.IsDBNull(14) ? "wipe_1" : r.GetString(14),
                Mode = r.IsDBNull(15) ? "PvP" : r.GetString(15),
                Favorite = favs.Contains(id),
            });
        }
        return list;
    }

    public void ToggleFavoriteServer(string serverId, bool fav)
    {
        if (!File.Exists(_metaDbPath)) return;
        using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        if (fav)
        {
            cmd.CommandText = "INSERT OR IGNORE INTO server_favorites (token, server_id, created_at) VALUES ('local_player', $sid, $ts)";
            cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }
        else
        {
            cmd.CommandText = "DELETE FROM server_favorites WHERE token = 'local_player' AND server_id = $sid";
        }
        cmd.Parameters.AddWithValue("$sid", serverId);
        cmd.ExecuteNonQuery();
    }

    public List<WorkshopSkinDef> LoadWorkshopSkins()
    {
        var list = new List<WorkshopSkinDef>(GameData.Instance.DefaultSkins);
        if (!File.Exists(_metaDbPath)) return list;

        using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, title, description, author_name, finish_json, likes, published FROM workshop_skins";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            try
            {
                var fin = JsonSerializer.Deserialize<SkinFinishConfig>(r.GetString(4)) ?? new SkinFinishConfig();
                list.Add(new WorkshopSkinDef
                {
                    Id = r.GetString(0),
                    Name = r.GetString(1),
                    Description = r.GetString(2),
                    Author = r.GetString(3),
                    Finish = fin,
                    Likes = r.GetInt32(5),
                    IsPublic = r.GetInt32(6) != 0,
                });
            }
            catch { }
        }
        return list;
    }

    public void SaveCustomSkin(WorkshopSkinDef skin)
    {
        if (!File.Exists(_metaDbPath)) return;
        using var conn = new SqliteConnection($"Data Source={_metaDbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT OR REPLACE INTO workshop_skins (id, title, description, category, target_item_id, author_token, author_name, finish_json, published, likes, created_at, updated_at)
                            VALUES ($id, $title, $desc, $cat, $tgt, 'local_player', $auth, $fin, 1, $likes, $ts, $ts)";
        cmd.Parameters.AddWithValue("$id", skin.Id);
        cmd.Parameters.AddWithValue("$title", skin.Name);
        cmd.Parameters.AddWithValue("$desc", skin.Description);
        cmd.Parameters.AddWithValue("$cat", skin.Finish.Category);
        cmd.Parameters.AddWithValue("$tgt", skin.Finish.TargetId);
        cmd.Parameters.AddWithValue("$auth", skin.Author);
        cmd.Parameters.AddWithValue("$fin", JsonSerializer.Serialize(skin.Finish));
        cmd.Parameters.AddWithValue("$likes", skin.Likes);
        cmd.Parameters.AddWithValue("$ts", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        cmd.ExecuteNonQuery();
    }

    public void SelectWorldDatabase(string dbFile)
    {
        if (string.IsNullOrEmpty(dbFile)) dbFile = "world_official_eu_2x.db";
        _activeWorldDbPath = Path.Combine(_userDataDir, dbFile);
        if (!File.Exists(_activeWorldDbPath))
        {
            string fallback = Path.Combine(_userDataDir, "world_official_eu_2x.db");
            if (File.Exists(fallback)) File.Copy(fallback, _activeWorldDbPath);
        }
    }

    public void SaveWorldState(PlayerController player, CraftingManager crafting, IEnumerable<StructureState> structures, IEnumerable<SleepingBagInfo> bags)
    {
        if (!File.Exists(_activeWorldDbPath)) return;
        using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
        conn.Open();
        using var tx = conn.BeginTransaction();

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"INSERT OR REPLACE INTO players
                (id, token, name, x, y, z, yaw, pitch, hp, hunger, thirst, temp, rad, alive, inventory_json, hotbar_json, equipment_json, selected_hotbar, unlocked_recipes_json, xp, level, achievements_json, updated_at)
                VALUES ('local_player', 'local_player', $name, $x, $y, $z, $yaw, $pitch, $hp, $hun, $thi, $tmp, $rad, $alive, $inv, $hot, $eq, $sel, $rec, $xp, $lvl, $ach, $ts)";
            cmd.Parameters.AddWithValue("$name", GameConfig.Instance.Current.PlayerName);
            cmd.Parameters.AddWithValue("$x", player.GlobalPosition.X);
            cmd.Parameters.AddWithValue("$y", player.GlobalPosition.Y);
            cmd.Parameters.AddWithValue("$z", player.GlobalPosition.Z);
            cmd.Parameters.AddWithValue("$yaw", player.BodyYaw);
            cmd.Parameters.AddWithValue("$pitch", player.LookPitch);
            cmd.Parameters.AddWithValue("$hp", player.Vitals.Hp);
            cmd.Parameters.AddWithValue("$hun", player.Vitals.Hunger);
            cmd.Parameters.AddWithValue("$thi", player.Vitals.Thirst);
            cmd.Parameters.AddWithValue("$tmp", player.Vitals.Temperature);
            cmd.Parameters.AddWithValue("$rad", player.Vitals.Radiation);
            cmd.Parameters.AddWithValue("$alive", player.Vitals.Status == "alive" ? 1 : 0);
            cmd.Parameters.AddWithValue("$inv", JsonSerializer.Serialize(player.Inventory.Main));
            cmd.Parameters.AddWithValue("$hot", JsonSerializer.Serialize(player.Inventory.Hotbar));
            cmd.Parameters.AddWithValue("$eq", JsonSerializer.Serialize(player.Inventory.Equipment));
            cmd.Parameters.AddWithValue("$sel", player.Inventory.SelectedHotbarIndex);
            cmd.Parameters.AddWithValue("$rec", JsonSerializer.Serialize(crafting.UnlockedRecipes));
            cmd.Parameters.AddWithValue("$xp", player.Vitals.Xp);
            cmd.Parameters.AddWithValue("$lvl", player.Vitals.Level);
            cmd.Parameters.AddWithValue("$ach", JsonSerializer.Serialize(player.Vitals.UnlockedAchievements));
            cmd.Parameters.AddWithValue("$ts", now);
            cmd.ExecuteNonQuery();
        }

        using (var del = conn.CreateCommand()) { del.Transaction = tx; del.CommandText = "DELETE FROM structures"; del.ExecuteNonQuery(); }
        foreach (var s in structures)
        {
            using var sc = conn.CreateCommand();
            sc.Transaction = tx;
            sc.CommandText = @"INSERT INTO structures (id, type, tier, x, y, z, rot_y, hp, max_hp, owner_id, owner_name, has_code_lock, code_hash, is_locked, is_open, authorized_ids_json, created_at)
                               VALUES ($id, $t, $tier, $x, $y, $z, $ry, $hp, $mhp, $oid, $oname, $hcl, $pin, $lck, $opn, $auth, $ts)";
            sc.Parameters.AddWithValue("$id", s.Id);
            sc.Parameters.AddWithValue("$t", s.Type);
            sc.Parameters.AddWithValue("$tier", s.Tier);
            sc.Parameters.AddWithValue("$x", s.X);
            sc.Parameters.AddWithValue("$y", s.Y);
            sc.Parameters.AddWithValue("$z", s.Z);
            sc.Parameters.AddWithValue("$ry", s.RotY);
            sc.Parameters.AddWithValue("$hp", s.Hp);
            sc.Parameters.AddWithValue("$mhp", s.MaxHp);
            sc.Parameters.AddWithValue("$oid", s.OwnerId);
            sc.Parameters.AddWithValue("$oname", s.OwnerName);
            sc.Parameters.AddWithValue("$hcl", s.HasCodeLock ? 1 : 0);
            sc.Parameters.AddWithValue("$pin", (object?)s.PinCode ?? DBNull.Value);
            sc.Parameters.AddWithValue("$lck", s.IsLocked ? 1 : 0);
            sc.Parameters.AddWithValue("$opn", s.IsOpen ? 1 : 0);
            sc.Parameters.AddWithValue("$auth", JsonSerializer.Serialize(s.AuthorizedIds));
            sc.Parameters.AddWithValue("$ts", now);
            sc.ExecuteNonQuery();
        }

        using (var delB = conn.CreateCommand()) { delB.Transaction = tx; delB.CommandText = "DELETE FROM sleeping_bags WHERE owner_id = 'local_player'"; delB.ExecuteNonQuery(); }
        foreach (var b in bags)
        {
            using var bc = conn.CreateCommand();
            bc.Transaction = tx;
            bc.CommandText = "INSERT INTO sleeping_bags (id, owner_id, name, x, y, z, cooldown_until) VALUES ($id, $oid, $name, $x, $y, $z, 0)";
            bc.Parameters.AddWithValue("$id", b.Id);
            bc.Parameters.AddWithValue("$oid", b.OwnerId);
            bc.Parameters.AddWithValue("$name", b.Name);
            bc.Parameters.AddWithValue("$x", b.X);
            bc.Parameters.AddWithValue("$y", b.Y);
            bc.Parameters.AddWithValue("$z", b.Z);
            bc.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public bool LoadWorldState(PlayerController player, CraftingManager crafting, Action<StructureState> addStructure, List<SleepingBagInfo> bags)
    {
        if (!File.Exists(_activeWorldDbPath)) return false;
        using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
        conn.Open();

        bool loadedPlayer = false;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT x, y, z, hp, hunger, thirst, temp, rad, alive, inventory_json, hotbar_json, equipment_json, selected_hotbar, unlocked_recipes_json, xp, level, achievements_json FROM players WHERE token = 'local_player' LIMIT 1";
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                loadedPlayer = true;
                player.TeleportTo(new Vector3(r.GetFloat(0), r.GetFloat(1) + 0.2f, r.GetFloat(2)));
                player.Vitals.Hp = r.GetFloat(3);
                player.Vitals.Hunger = r.GetFloat(4);
                player.Vitals.Thirst = r.GetFloat(5);
                player.Vitals.Temperature = r.GetFloat(6);
                player.Vitals.Radiation = r.GetFloat(7);
                player.Vitals.Status = r.GetInt32(8) != 0 ? "alive" : "dead";

                var mainArr = JsonSerializer.Deserialize<ItemStack?[]>(r.GetString(9));
                if (mainArr != null) Array.Copy(mainArr, player.Inventory.Main, Math.Min(mainArr.Length, InventorySystem.MainSlotsCount));
                var hotArr = JsonSerializer.Deserialize<ItemStack?[]>(r.GetString(10));
                if (hotArr != null) Array.Copy(hotArr, player.Inventory.Hotbar, Math.Min(hotArr.Length, InventorySystem.HotbarSlotsCount));
                var eqMap = JsonSerializer.Deserialize<Dictionary<string, ItemStack?>>(r.GetString(11));
                if (eqMap != null) foreach (var kv in eqMap) player.Inventory.Equipment[kv.Key] = kv.Value;

                player.Inventory.SelectHotbar(r.GetInt32(12));
                var rec = JsonSerializer.Deserialize<List<string>>(r.GetString(13));
                if (rec != null) foreach (var id in rec) crafting.UnlockedRecipes.Add(id);

                player.Vitals.Xp = r.IsDBNull(14) ? 0 : r.GetInt32(14);
                player.Vitals.Level = r.IsDBNull(15) ? 1 : r.GetInt32(15);
                var achs = JsonSerializer.Deserialize<List<string>>(r.IsDBNull(16) ? "[]" : r.GetString(16));
                if (achs != null) foreach (var a in achs) player.Vitals.UnlockedAchievements.Add(a);
                EventBus.Instance.EmitInventoryChanged();
                EventBus.Instance.EmitVitalsChanged();
            }
        }

        using (var sc = conn.CreateCommand())
        {
            sc.CommandText = "SELECT id, type, tier, x, y, z, rot_y, hp, max_hp, owner_id, owner_name, has_code_lock, code_hash, is_locked, is_open, authorized_ids_json FROM structures";
            using var r = sc.ExecuteReader();
            while (r.Read())
            {
                addStructure(new StructureState
                {
                    Id = r.GetString(0),
                    Type = r.GetString(1),
                    Tier = r.GetString(2),
                    X = r.GetFloat(3), Y = r.GetFloat(4), Z = r.GetFloat(5), RotY = r.GetFloat(6),
                    Hp = r.GetFloat(7), MaxHp = r.GetFloat(8),
                    OwnerId = r.GetString(9), OwnerName = r.GetString(10),
                    HasCodeLock = r.GetInt32(11) != 0,
                    PinCode = r.IsDBNull(12) ? null : r.GetString(12),
                    IsLocked = r.GetInt32(13) != 0,
                    IsOpen = r.GetInt32(14) != 0,
                    AuthorizedIds = JsonSerializer.Deserialize<List<string>>(r.GetString(15)) ?? new(),
                });
            }
        }

        bags.Clear();
        using (var bc = conn.CreateCommand())
        {
            bc.CommandText = "SELECT id, owner_id, name, x, y, z FROM sleeping_bags WHERE owner_id = 'local_player'";
            using var r = bc.ExecuteReader();
            while (r.Read())
            {
                bags.Add(new SleepingBagInfo
                {
                    Id = r.GetString(0), OwnerId = r.GetString(1), Name = r.GetString(2),
                    X = r.GetFloat(3), Y = r.GetFloat(4), Z = r.GetFloat(5),
                });
            }
        }

        return loadedPlayer;
    }

    public void WipeActiveWorld()
    {
        if (!File.Exists(_activeWorldDbPath)) return;
        using var conn = new SqliteConnection($"Data Source={_activeWorldDbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM players; DELETE FROM structures; DELETE FROM sleeping_bags; DELETE FROM containers; DELETE FROM corpses; DELETE FROM world_drops;";
        cmd.ExecuteNonQuery();
    }
}
