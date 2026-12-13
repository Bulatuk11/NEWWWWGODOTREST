using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace IronfallGodot.Core;

public static class GameConstants
{
    public const float MaxHunger = 500f;
    public const float MaxThirst = 250f;
    public const float WorldHalfSize = 1300f;
    public const float WaterLevel = 0.0f;
    public const float GridSize = 4.0f;
    public const float WallHeight = 3.2f;
    public const int MapGridCols = 26;
    public const uint DefaultWorldSeed = 133742u;
    public const float TcAuthRadius = 22.0f;
    public const float BarrelBreakMaxHp = 50f;
}

public static class BuildingTierUtil
{
    public static readonly string[] Order = { "twig", "wood", "stone", "metal", "armored" };

    public static string? GetNextTier(string tier)
    {
        int idx = Array.IndexOf(Order, tier);
        return idx >= 0 && idx + 1 < Order.Length ? Order[idx + 1] : null;
    }
}

public static class GameMath
{
    public static float Hypot(float x, float y) => MathF.Sqrt(x * x + y * y);
}

public class ItemHarvestPower
{
    [JsonPropertyName("wood")] public float Wood { get; set; }
    [JsonPropertyName("stone")] public float Stone { get; set; }
    [JsonPropertyName("ore")] public float Ore { get; set; }
    [JsonPropertyName("flesh")] public float Flesh { get; set; }
}

public class ItemDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("usageText")] public string? UsageText { get; set; }
    [JsonPropertyName("category")] public string Category { get; set; } = "resource";
    [JsonPropertyName("rarity")] public string Rarity { get; set; } = "common";
    [JsonPropertyName("maxStack")] public int MaxStack { get; set; } = 1;
    [JsonPropertyName("weight")] public float Weight { get; set; } = 0.1f;
    [JsonPropertyName("iconKey")] public string IconKey { get; set; } = "rock";

    [JsonPropertyName("damage")] public float? Damage { get; set; }
    [JsonPropertyName("fireRate")] public float? FireRate { get; set; }
    [JsonPropertyName("range")] public float? Range { get; set; }
    [JsonPropertyName("spread")] public float? Spread { get; set; }
    [JsonPropertyName("recoil")] public float? Recoil { get; set; }
    [JsonPropertyName("magSize")] public int? MagSize { get; set; }
    [JsonPropertyName("reloadTime")] public float? ReloadTime { get; set; }
    [JsonPropertyName("ammoId")] public string? AmmoId { get; set; }
    [JsonPropertyName("pelletCount")] public int? PelletCount { get; set; }
    [JsonPropertyName("isMelee")] public bool? IsMelee { get; set; }
    [JsonPropertyName("isRanged")] public bool? IsRanged { get; set; }
    [JsonPropertyName("isExplosive")] public bool? IsExplosive { get; set; }
    [JsonPropertyName("projectileSpeed")] public float? ProjectileSpeed { get; set; }
    [JsonPropertyName("splashRadius")] public float? SplashRadius { get; set; }
    [JsonPropertyName("structureDamage")] public float? StructureDamage { get; set; }
    [JsonPropertyName("harvestPower")] public ItemHarvestPower? HarvestPower { get; set; }

    [JsonPropertyName("equipSlot")] public string? EquipSlot { get; set; }
    [JsonPropertyName("fullBody")] public bool? FullBody { get; set; }
    [JsonPropertyName("armorBonus")] public float? ArmorBonus { get; set; }
    [JsonPropertyName("radProtect")] public float? RadProtect { get; set; }
    [JsonPropertyName("coldProtect")] public float? ColdProtect { get; set; }
    [JsonPropertyName("healAmount")] public float? HealAmount { get; set; }
    [JsonPropertyName("hungerRestore")] public float? HungerRestore { get; set; }
    [JsonPropertyName("thirstRestore")] public float? ThirstRestore { get; set; }
    [JsonPropertyName("radReduce")] public float? RadReduce { get; set; }
    [JsonPropertyName("keycardTier")] public string? KeycardTier { get; set; }
    [JsonPropertyName("scrapValue")] public int? ScrapValue { get; set; }
    [JsonPropertyName("deployStructureType")] public string? DeployStructureType { get; set; }
    [JsonPropertyName("attachmentSlot")] public string? AttachmentSlot { get; set; }
}

public class ItemStack
{
    [JsonPropertyName("itemId")] public string ItemId { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; } = 1;
    [JsonPropertyName("ammo")] public int? Ammo { get; set; }
    [JsonPropertyName("durability")] public float? Durability { get; set; }
    [JsonPropertyName("attachments")] public List<string>? Attachments { get; set; }

    public ItemStack Clone() => new()
    {
        ItemId = ItemId,
        Qty = Qty,
        Ammo = Ammo,
        Durability = Durability,
        Attachments = Attachments != null ? new List<string>(Attachments) : null,
    };
}

public class EffectiveWeaponStats
{
    public float Damage { get; set; }
    public float Range { get; set; }
    public float Spread { get; set; }
    public float Recoil { get; set; }
    public int MagSize { get; set; }
    public float FireRate { get; set; }
    public float ReloadTime { get; set; }
    public bool IsSuppressed { get; set; }
    public bool HasHoloSight { get; set; }
    public bool HasHandmadeSight { get; set; }
    public bool HasFlashlight { get; set; }
    public bool HasLaser { get; set; }
    public bool HasExtendedMag { get; set; }
    public float AdsZoom { get; set; } = 1.15f;
}

public class RecipeIngredient
{
    [JsonPropertyName("itemId")] public string ItemId { get; set; } = "";
    [JsonPropertyName("qty")] public int Qty { get; set; }
}

public class RecipeDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("outputItemId")] public string OutputItemId { get; set; } = "";
    [JsonPropertyName("outputQty")] public int OutputQty { get; set; } = 1;
    [JsonPropertyName("ingredients")] public List<RecipeIngredient> Ingredients { get; set; } = new();
    [JsonPropertyName("craftTime")] public float CraftTime { get; set; } = 1f;
    [JsonPropertyName("workbenchLevel")] public int WorkbenchLevel { get; set; }
    [JsonPropertyName("blueprintCost")] public int? BlueprintCost { get; set; }
    [JsonPropertyName("defaultUnlocked")] public bool DefaultUnlocked { get; set; }
}

public class TechTreeNodeDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("recipeId")] public string RecipeId { get; set; } = "";
    [JsonPropertyName("workbenchTier")] public int WorkbenchTier { get; set; } = 1;
    [JsonPropertyName("scrapCost")] public int ScrapCost { get; set; }
    [JsonPropertyName("col")] public int Col { get; set; }
    [JsonPropertyName("row")] public int Row { get; set; }
    [JsonPropertyName("parentIds")] public List<string> ParentIds { get; set; } = new();
}

public class TraderOfferDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("giveItemId")] public string GiveItemId { get; set; } = "";
    [JsonPropertyName("giveQty")] public int GiveQty { get; set; }
    [JsonPropertyName("costItemId")] public string CostItemId { get; set; } = "";
    [JsonPropertyName("costQty")] public int CostQty { get; set; }
    [JsonPropertyName("label")] public string Label { get; set; } = "";
}

public class BuildingPieceConfig
{
    [JsonPropertyName("label")] public string Label { get; set; } = "";
    [JsonPropertyName("woodCost")] public int WoodCost { get; set; }
    [JsonPropertyName("baseHp")] public float BaseHp { get; set; }
    [JsonPropertyName("description")] public string Description { get; set; } = "";
}

public class AchievementDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("desc")] public string Desc { get; set; } = "";
    [JsonPropertyName("xpReward")] public int XpReward { get; set; }
}

public class ViewmodelPoseConfig
{
    [JsonPropertyName("gripMode")] public string GripMode { get; set; } = "one_hand_consumable";
    [JsonPropertyName("swingStyle")] public string SwingStyle { get; set; } = "stab";
    [JsonPropertyName("showLeftArm")] public bool ShowLeftArm { get; set; }
    [JsonPropertyName("showRightArm")] public bool ShowRightArm { get; set; } = true;
    [JsonPropertyName("itemPos")] public float[] ItemPos { get; set; } = { 0.165f, -0.14f, -0.35f };
    [JsonPropertyName("itemRot")] public float[] ItemRot { get; set; } = { 0.22f, -0.22f, 0.08f };
    [JsonPropertyName("itemScale")] public float ItemScale { get; set; } = 0.92f;
    [JsonPropertyName("aimItemPos")] public float[]? AimItemPos { get; set; }
    [JsonPropertyName("aimItemRot")] public float[]? AimItemRot { get; set; }
    [JsonPropertyName("rightHandPos")] public float[] RightHandPos { get; set; } = { 0.18f, -0.18f, -0.33f };
    [JsonPropertyName("rightHandRot")] public float[] RightHandRot { get; set; } = { 0.34f, -0.14f, 0.78f };
    [JsonPropertyName("leftHandPos")] public float[]? LeftHandPos { get; set; }
    [JsonPropertyName("leftHandRot")] public float[]? LeftHandRot { get; set; }
    [JsonPropertyName("aimRightHandPos")] public float[]? AimRightHandPos { get; set; }
    [JsonPropertyName("aimLeftHandPos")] public float[]? AimLeftHandPos { get; set; }
}

public class WeaponMetaDef
{
    [JsonPropertyName("gripOrigin")] public float[] GripOrigin { get; set; } = { 0f, -0.086f, 0.078f };
    [JsonPropertyName("muzzlePos")] public float[] MuzzlePos { get; set; } = { 0f, 0.024f, -0.68f };
    [JsonPropertyName("magRestY")] public float MagRestY { get; set; } = -0.115f;
    [JsonPropertyName("pumpRestZ")] public float PumpRestZ { get; set; } = -0.29f;
    [JsonPropertyName("hasRemovableMag")] public bool HasRemovableMag { get; set; }
    [JsonPropertyName("hasShotgunPump")] public bool HasShotgunPump { get; set; }
}

public class PoiDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("radius")] public float Radius { get; set; }
    [JsonPropertyName("radiation")] public float Radiation { get; set; }
    [JsonPropertyName("safeZone")] public bool? SafeZone { get; set; }
    [JsonPropertyName("cardTier")] public string? CardTier { get; set; }
    [JsonPropertyName("padHeight")] public float? PadHeight { get; set; }
}

public class MicroPoiDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("radius")] public float Radius { get; set; }
}

public class RoadPolylineDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("surface")] public string Surface { get; set; } = "asphalt";
    [JsonPropertyName("halfWidth")] public float HalfWidth { get; set; } = 4.5f;
    [JsonPropertyName("points")] public List<float[]> Points { get; set; } = new();
}

public class WaterfallSiteDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("topY")] public float TopY { get; set; }
    [JsonPropertyName("botY")] public float BotY { get; set; }
    [JsonPropertyName("width")] public float Width { get; set; }
    [JsonPropertyName("dirX")] public float DirX { get; set; }
    [JsonPropertyName("dirZ")] public float DirZ { get; set; }
}

public class MonumentBoxCollider
{
    [JsonPropertyName("min")] public float[] Min { get; set; } = { 0, 0, 0 };
    [JsonPropertyName("max")] public float[] Max { get; set; } = { 0, 0, 0 };
}

public class MonumentObbDef
{
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("yMin")] public float YMin { get; set; }
    [JsonPropertyName("yMax")] public float YMax { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("rotY")] public float RotY { get; set; }
    [JsonPropertyName("hx")] public float Hx { get; set; }
    [JsonPropertyName("hz")] public float Hz { get; set; }
}

public class MonumentFloorDef
{
    [JsonPropertyName("minX")] public float MinX { get; set; }
    [JsonPropertyName("maxX")] public float MaxX { get; set; }
    [JsonPropertyName("minZ")] public float MinZ { get; set; }
    [JsonPropertyName("maxZ")] public float MaxZ { get; set; }
    [JsonPropertyName("yTop")] public float YTop { get; set; }
}

public class MonumentLightDef
{
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("y")] public float Y { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("color")] public string Color { get; set; } = "#ffffff";
    [JsonPropertyName("intensity")] public float Intensity { get; set; } = 1f;
    [JsonPropertyName("distance")] public float Distance { get; set; } = 15f;
}

public class MonumentInstanceMeta
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("x")] public float X { get; set; }
    [JsonPropertyName("z")] public float Z { get; set; }
    [JsonPropertyName("radius")] public float Radius { get; set; }
    [JsonPropertyName("alwaysShowDist")] public float AlwaysShowDist { get; set; }
    [JsonPropertyName("colliders")] public List<MonumentBoxCollider> Colliders { get; set; } = new();
    [JsonPropertyName("obbs")] public List<MonumentObbDef> Obbs { get; set; } = new();
    [JsonPropertyName("floors")] public List<MonumentFloorDef> Floors { get; set; } = new();
    [JsonPropertyName("lights")] public List<MonumentLightDef> Lights { get; set; } = new();
}

public class ResourceNodeState
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "tree";
    public int Variant { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Scale { get; set; } = 1f;
    public float RotY { get; set; }
    public float Hp { get; set; }
    public float MaxHp { get; set; }
    public bool Alive { get; set; } = true;
    public double RespawnAt { get; set; }
    public float WeakspotAngle { get; set; }
    public float WeakspotHeight { get; set; } = 1.35f;
}

public class StructureState
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "foundation";
    public string Tier { get; set; } = "twig";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float RotY { get; set; }
    public float Hp { get; set; }
    public float MaxHp { get; set; }
    public string OwnerId { get; set; } = "local_player";
    public string OwnerName { get; set; } = "Выживший";
    public string? ClanId { get; set; }
    public bool HasCodeLock { get; set; }
    public bool IsLocked { get; set; }
    public string? PinCode { get; set; }
    public bool IsOpen { get; set; }
    public List<string> AuthorizedIds { get; set; } = new();
    public string? SkinId { get; set; }
}

public class ContainerState
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "crate_wood";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float RotY { get; set; }
    public List<ItemStack?> Items { get; set; } = new();
    public string? StructureId { get; set; }
    public double LockedUntil { get; set; }
    public double ExpiresAt { get; set; }
    public string? Label { get; set; }
    public int Variant { get; set; }
    public bool IsOpen { get; set; }
    public float BarrelHp { get; set; } = 50f;
    public float MaxBarrelHp { get; set; } = 50f;
    public double RespawnAt { get; set; }
}

public class WorldDropState
{
    public string Id { get; set; } = "";
    public ItemStack Stack { get; set; } = new();
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float RotY { get; set; }
    public double ExpiresAt { get; set; }
}

public class DeadCorpseState
{
    public string Id { get; set; } = "";
    public string PlayerId { get; set; } = "";
    public string PlayerName { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }
    public double CreatedAt { get; set; }
    public double ExpiresAt { get; set; }
    public string ContainerId { get; set; } = "";
}

public class SleepingBagInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "Спальный мешок";
    public string OwnerId { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public double LastUsedAt { get; set; }
}

public class WorldInteractableState
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "recycler"; // keycard_door, oneway_door, oneway_switch, oil_rig_switch, elevator, recycler, item_pickup
    public string MonumentId { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float RotY { get; set; }
    public string? CardTier { get; set; }
    public bool IsOpen { get; set; }
    public float CurrentY { get; set; }
    public float MinY { get; set; }
    public float MaxY { get; set; }
    public string? LinkedId { get; set; }
    public string? PickupItemId { get; set; }
}

public class SkinFinishConfig
{
    [JsonPropertyName("targetId")] public string TargetId { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "weapon";
    [JsonPropertyName("pattern")] public string Pattern { get; set; } = "solid";
    [JsonPropertyName("primaryColor")] public string PrimaryColor { get; set; } = "#2b3038";
    [JsonPropertyName("secondaryColor")] public string SecondaryColor { get; set; } = "#b45309";
    [JsonPropertyName("accentColor")] public string AccentColor { get; set; } = "#f59e0b";
    [JsonPropertyName("metalness")] public float Metalness { get; set; } = 0.5f;
    [JsonPropertyName("roughness")] public float Roughness { get; set; } = 0.45f;
    [JsonPropertyName("emissive")] public bool Emissive { get; set; }
    [JsonPropertyName("emissiveIntensity")] public float EmissiveIntensity { get; set; }
}

public class WorkshopSkinDef
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("author")] public string Author { get; set; } = "Ironfall";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("finish")] public SkinFinishConfig Finish { get; set; } = new();
    [JsonPropertyName("likes")] public int Likes { get; set; }
    [JsonPropertyName("isPublic")] public bool IsPublic { get; set; } = true;
}

public class ServerInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "official";
    public string Region { get; set; } = "EU";
    public string MapName { get; set; } = "Ironfall Island";
    public int MapSize { get; set; } = 2600;
    public int MonumentCount { get; set; } = 23;
    public string Mode { get; set; } = "PvP";
    public string WipeId { get; set; } = "wipe_1";
    public string WipeSchedule { get; set; } = "Weekly";
    public long LastWipeAt { get; set; }
    public int MaxPlayers { get; set; } = 60;
    public int OnlinePlayers { get; set; } = 1;
    public float GatherScale { get; set; } = 2f;
    public float CraftScale { get; set; } = 1f;
    public string Status { get; set; } = "online";
    public string DbFile { get; set; } = "world_official_eu_2x.db";
    public bool Favorite { get; set; }
}

public class ClanInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Tag { get; set; } = "";
    public string LeaderId { get; set; } = "";
    public List<string> MemberIds { get; set; } = new();
    public Dictionary<string, string> MemberNames { get; set; } = new();
}

public class MaterialManifestEntry
{
    [JsonPropertyName("materialName")] public string MaterialName { get; set; } = "";
    [JsonPropertyName("color")] public string Color { get; set; } = "#ffffff";
    [JsonPropertyName("roughness")] public float Roughness { get; set; } = 0.7f;
    [JsonPropertyName("metalness")] public float Metalness { get; set; }
    [JsonPropertyName("emissive")] public string Emissive { get; set; } = "#000000";
    [JsonPropertyName("emissiveIntensity")] public float EmissiveIntensity { get; set; }
    [JsonPropertyName("transparent")] public bool Transparent { get; set; }
    [JsonPropertyName("opacity")] public float Opacity { get; set; } = 1f;
    [JsonPropertyName("alphaTest")] public float AlphaTest { get; set; }
    [JsonPropertyName("doubleSided")] public bool DoubleSided { get; set; }
    [JsonPropertyName("uvRepeat")] public float[] UvRepeat { get; set; } = { 1f, 1f };
    [JsonPropertyName("textures")] public Dictionary<string, string> Textures { get; set; } = new();
}

public class LootEntryConfig
{
    [JsonPropertyName("itemId")] public string ItemId { get; set; } = "";
    [JsonPropertyName("weight")] public float Weight { get; set; } = 1f;
    [JsonPropertyName("minQty")] public int MinQty { get; set; } = 1;
    [JsonPropertyName("maxQty")] public int MaxQty { get; set; } = 1;
}

public class LootSlotRule
{
    [JsonPropertyName("chance")] public float Chance { get; set; } = 1f;
    [JsonPropertyName("pool")] public List<LootEntryConfig> Pool { get; set; } = new();
}

public class ContainerLootConfig
{
    [JsonPropertyName("capacity")] public int Capacity { get; set; } = 12;
    [JsonPropertyName("respawnMs")] public int RespawnMs { get; set; } = 300000;
    [JsonPropertyName("slots")] public List<LootSlotRule> Slots { get; set; } = new();
}
