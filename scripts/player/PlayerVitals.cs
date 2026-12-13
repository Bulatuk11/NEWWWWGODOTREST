using Godot;
using System;
using System.Collections.Generic;
using IronfallGodot.Core;
using IronfallGodot.Inventory;
using IronfallGodot.World;

namespace IronfallGodot.Player;

public partial class PlayerVitals : Node
{
    public float Hp { get; set; } = 100f;
    public float MaxHp { get; set; } = 100f;
    public float Hunger { get; set; } = GameConstants.MaxHunger;
    public float Thirst { get; set; } = GameConstants.MaxThirst;
    public float Radiation { get; set; } = 0f;
    public float Bleeding { get; set; } = 0f;
    public float Oxygen { get; set; } = 100f;
    public float Temperature { get; set; } = 21f;
    public int Xp { get; set; } = 0;
    public int Level { get; set; } = 1;
    public readonly HashSet<string> UnlockedAchievements = new();

    public string Status { get; set; } = "alive"; // alive, wounded, dead, sleeping
    public float WoundedTimeLeft { get; set; } = 0f;
    public string LastDeathCause { get; set; } = "";
    public Vector3? LastDeathPos { get; set; }

    public int TreesChopped { get; set; }
    public int OresMined { get; set; }
    public int AnimalsKilled { get; set; }
    public int NpcsKilled { get; set; }
    public int StructuresBuilt { get; set; }
    public int ItemsCrafted { get; set; }

    private float _emitTimer;
    private readonly Random _rng = new();

    public int XpForNextLevel() => 120 + (Level - 1) * 90;

    public void GrantXp(int amount)
    {
        if (amount <= 0) return;
        Xp += amount;
        while (Xp >= XpForNextLevel())
        {
            Xp -= XpForNextLevel();
            Level++;
            EventBus.Instance.EmitNotification("Новый уровень!", $"Уровень выжившего: {Level}", "success");
        }
        EventBus.Instance.EmitVitalsChanged();
    }

    public void TryUnlockAchievement(string id)
    {
        if (UnlockedAchievements.Contains(id)) return;
        var def = GameData.Instance.Achievements.Find(a => a.Id == id);
        if (def == null) return;
        UnlockedAchievements.Add(id);
        EventBus.Instance.EmitNotification($"Достижение: {def.Name}", def.Desc, "achievement");
        GrantXp(def.XpReward);
    }

    public void ResetOnRespawn(bool wakeUp = false)
    {
        Hp = wakeUp ? 60f : 100f;
        Hunger = GameConstants.MaxHunger * 0.72f;
        Thirst = GameConstants.MaxThirst * 0.72f;
        Radiation = 0f;
        Bleeding = 0f;
        Oxygen = 100f;
        Status = "alive";
        WoundedTimeLeft = 0f;
        EventBus.Instance.EmitPlayerStatusChanged("alive");
        EventBus.Instance.EmitVitalsChanged();
    }

    public void TickVitals(float dt, Vector3 playerPos, bool headUnderWater, float timeOfDay, InventorySystem inv, float fireWarmthBonus)
    {
        if (Status == "dead") return;

        if (Status == "wounded")
        {
            WoundedTimeLeft -= dt;
            if (WoundedTimeLeft <= 0f)
            {
                // Chance to recover if hunger > 40%
                if (Hunger > GameConstants.MaxHunger * 0.4f && _rng.NextDouble() < 0.25)
                {
                    Status = "alive";
                    Hp = 18f;
                    EventBus.Instance.EmitPlayerStatusChanged("alive");
                    EventBus.Instance.EmitNotification("Вы пришли в себя", "Используйте бинт или шприц!", "warn");
                }
                else
                {
                    KillPlayer("Истёк кровью");
                }
            }
            _emitTimer += dt;
            if (_emitTimer >= 0.25f) { _emitTimer = 0f; EventBus.Instance.EmitVitalsChanged(); }
            return;
        }

        // Hunger & Thirst drain
        Hunger = MathF.Max(0f, Hunger - dt * 0.28f);
        Thirst = MathF.Max(0f, Thirst - dt * 0.34f);

        // Ambient temperature + equipment cold protection + campfire warmth
        int ambient = WorldNoise.GetAmbientTemp(playerPos.X, playerPos.Z, timeOfDay);
        var (_, radProt, coldProt) = inv.GetEquipmentTotals();
        float targetTemp = ambient + fireWarmthBonus;
        if (targetTemp < 10f)
            targetTemp = Mathf.Lerp(targetTemp, 16f, coldProt);
        Temperature = Mathf.Lerp(Temperature, targetTemp, dt * 0.45f);

        // Radiation zone
        float zoneRad = WorldNoise.GetZoneRadiation(playerPos.X, playerPos.Z);
        if (zoneRad > 0f)
        {
            float effRad = zoneRad * (1f - radProt);
            Radiation = MathF.Min(500f, Radiation + effRad * dt);
        }
        else if (Radiation > 0f)
        {
            Radiation = MathF.Max(0f, Radiation - dt * 2.5f);
        }

        // Oxygen underwater
        if (headUnderWater)
        {
            Oxygen = MathF.Max(0f, Oxygen - dt * 6.5f);
            if (Oxygen <= 0f) ApplyRawDamage(dt * 12f, "Утопление");
        }
        else
        {
            Oxygen = MathF.Min(100f, Oxygen + dt * 24f);
        }

        // Passive regen if well fed
        if (Hunger > GameConstants.MaxHunger * 0.5f && Thirst > GameConstants.MaxThirst * 0.4f && Bleeding <= 0f && Radiation < 20f && Temperature > 0f)
        {
            Hp = MathF.Min(MaxHp, Hp + dt * 1.15f);
        }

        // Status penalties
        if (Hunger <= 0f || Thirst <= 0f) ApplyRawDamage(dt * 1.8f, Hunger <= 0f ? "Голод" : "Обезвоживание");
        if (Radiation > 65f) ApplyRawDamage(dt * ((Radiation - 65f) * 0.045f), "Радиация");
        if (Temperature < -4f) ApplyRawDamage(dt * 1.4f, "Переохлаждение");
        if (Bleeding > 0f)
        {
            ApplyRawDamage(dt * (Bleeding * 0.35f), "Кровотечение");
            Bleeding = MathF.Max(0f, Bleeding - dt * 0.45f);
        }

        _emitTimer += dt;
        if (_emitTimer >= 0.25f)
        {
            _emitTimer = 0f;
            EventBus.Instance.EmitVitalsChanged();
        }
    }

    public void TakeDamage(float rawDmg, InventorySystem inv, string source, bool addBleed = false)
    {
        if (Status == "dead") return;
        var (armor, _, _) = inv.GetEquipmentTotals();
        float mitigated = rawDmg * (1f - Math.Clamp(armor / 120f, 0f, 0.72f));
        if (addBleed) Bleeding = MathF.Min(50f, Bleeding + mitigated * 0.35f);
        ApplyRawDamage(mitigated, source);
    }

    private void ApplyRawDamage(float dmg, string source)
    {
        if (Status == "dead") return;
        Hp -= dmg;
        if (Hp <= 0f)
        {
            if (Status == "alive")
            {
                Hp = 0f;
                Status = "wounded";
                WoundedTimeLeft = 35f;
                LastDeathCause = source;
                EventBus.Instance.EmitPlayerStatusChanged("wounded");
            }
            else
            {
                KillPlayer(source);
            }
        }
        EventBus.Instance.EmitVitalsChanged();
    }

    public void KillPlayer(string cause)
    {
        if (Status == "dead") return;
        Hp = 0f;
        Status = "dead";
        LastDeathCause = cause;
        EventBus.Instance.EmitPlayerStatusChanged("dead");
        EventBus.Instance.EmitVitalsChanged();
    }

    public bool UseConsumableOrMedical(ItemDef def)
    {
        if (Status != "alive") return false;
        bool used = false;
        if (def.HealAmount is > 0)
        {
            Hp = MathF.Min(MaxHp, Hp + def.HealAmount.Value);
            Bleeding = MathF.Max(0f, Bleeding - (def.Id == "bandage" ? 25f : 12f));
            used = true;
        }
        if (def.HungerRestore is > 0)
        {
            Hunger = MathF.Min(GameConstants.MaxHunger, Hunger + def.HungerRestore.Value);
            used = true;
        }
        if (def.ThirstRestore is > 0)
        {
            Thirst = MathF.Min(GameConstants.MaxThirst, Thirst + def.ThirstRestore.Value);
            used = true;
        }
        if (def.RadReduce is > 0)
        {
            Radiation = MathF.Max(0f, Radiation - def.RadReduce.Value);
            used = true;
        }
        if (used) EventBus.Instance.EmitVitalsChanged();
        return used;
    }
}
