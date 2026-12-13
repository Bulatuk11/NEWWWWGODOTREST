using Godot;
using System;

namespace IronfallGodot.Core;

public partial class EventBus : Node
{
    public static EventBus Instance { get; private set; } = null!;

    public override void _EnterTree()
    {
        Instance = this;
    }

    public event Action? VitalsChanged;
    public event Action? InventoryChanged;
    public event Action<int>? HotbarSlotSelected;
    public event Action<string>? InteractionPromptChanged;
    public event Action<bool>? HitmarkerTriggered; // bool = headshot/kill
    public event Action<string, string, string>? NotificationRaised; // title, body, kind
    public event Action<string, string, string>? ChatMessageReceived; // sender, channel, text
    public event Action<string, string>? KillFeedAdded; // killer, victim
    public event Action<string?>? PanelToggleRequested; // inventory, map, craft, techtree, social, workshop, settings, console
    public event Action<ContainerState>? ContainerOpened;
    public event Action<StructureState>? StationOpened;
    public event Action? TraderOpened;
    public event Action<StructureState>? CodeLockPromptRequested;
    public event Action<string, float>? WorldEventBannerRaised;
    public event Action<string, float>? WeatherChanged;
    public event Action? BuildingModeChanged;
    public event Action<string>? PlayerStatusChanged; // alive, wounded, dead, sleeping
    public event Action<int>? WorkbenchProximityChanged;
    public event Action<string?>? ActivePoiChanged;

    public void EmitVitalsChanged() => VitalsChanged?.Invoke();
    public void EmitInventoryChanged() => InventoryChanged?.Invoke();
    public void EmitHotbarSlotSelected(int slot) => HotbarSlotSelected?.Invoke(slot);
    public void EmitInteractionPrompt(string text) => InteractionPromptChanged?.Invoke(text);
    public void EmitHitmarker(bool lethal) => HitmarkerTriggered?.Invoke(lethal);
    public void EmitNotification(string title, string body, string kind = "info") => NotificationRaised?.Invoke(title, body, kind);
    public void EmitChatMessage(string sender, string channel, string text) => ChatMessageReceived?.Invoke(sender, channel, text);
    public void EmitKillFeed(string killer, string victim) => KillFeedAdded?.Invoke(killer, victim);
    public void EmitPanelToggle(string? panel) => PanelToggleRequested?.Invoke(panel);
    public void EmitContainerOpened(ContainerState container) => ContainerOpened?.Invoke(container);
    public void EmitStationOpened(StructureState station) => StationOpened?.Invoke(station);
    public void EmitTraderOpened() => TraderOpened?.Invoke();
    public void EmitCodeLockPrompt(StructureState structure) => CodeLockPromptRequested?.Invoke(structure);
    public void EmitWorldEventBanner(string text, float duration = 7f) => WorldEventBannerRaised?.Invoke(text, duration);
    public void EmitWeatherChanged(string weatherType, float intensity) => WeatherChanged?.Invoke(weatherType, intensity);
    public void EmitBuildingModeChanged() => BuildingModeChanged?.Invoke();
    public void EmitPlayerStatusChanged(string status) => PlayerStatusChanged?.Invoke(status);
    public void EmitWorkbenchProximityChanged(int tier) => WorkbenchProximityChanged?.Invoke(tier);
    public void EmitActivePoiChanged(string? poiName) => ActivePoiChanged?.Invoke(poiName);
}
