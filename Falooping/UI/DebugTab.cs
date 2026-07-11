using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Falooping.Data;

namespace Falooping.UI;

public class DebugTab : ITab
{
    private readonly GameData _gameData;

    // Game data never changes, so we build our data once instead of filtering on every frame
    private record PoiEntry(string ZoneId, string ZoneName, int PointId, int X, int Y, List<string> Mobs);
    private readonly List<PoiEntry> _poiEntries;

    public string Name => "Debug";

    public DebugTab(GameData gameData)
    {
        _gameData = gameData;

        var poiMobs = _gameData.Mobs.Values
            .SelectMany(mob =>
            {
                var mobName = mob.Name.GetValueOrDefault("en", mob.Id);
                var isMultiPhaseSs = mob.Rank == "SS"
                    && mob.Windows.Sum(w => w.Phases.Count) >= 2;

                return mob.ZoneIds.SelectMany(zoneId =>
                    mob.Windows.SelectMany(window =>
                        window.Phases.Select((phase, pi) => (pi, phase))
                            .Where(x => x.phase.MobId == null)
                            .SelectMany(x =>
                            {
                                var label = isMultiPhaseSs && x.pi == 0
                                    ? $"{mobName} (minion)"
                                    : mobName;
                                return x.phase.ZonePoiIds.Select(
                                    poiId => (Key: (zoneId, poiId), Label: label));
                            })));
            })
            .GroupBy(x => x.Key)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Label).Distinct().ToList());

        _poiEntries = _gameData.Zones
            .SelectMany(z => z.Value.MobPoints
                .Select(p => new PoiEntry(
                    z.Key,
                    z.Value.Name.GetValueOrDefault("en", z.Key),
                    p.Id,
                    p.X,
                    p.Y,
                    poiMobs.GetValueOrDefault((z.Key, p.Id)) ?? [])))
            .ToList();
    }

    public void Draw()
    {
        var tableFlags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg
            | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.SizingFixedFit;

        if (ImGui.BeginTabBar("##DebugSubTabs"))
        {
            DrawStatusInfo();
            DrawWorldsTable(tableFlags);
            DrawZonesTable(tableFlags);
            DrawMobsTable(tableFlags);
            DrawPoisTable(tableFlags);
            ImGui.EndTabBar();
        }
    }

    private void DrawStatusInfo()
    {
        if (!ImGui.BeginTabItem("Status")) return;

        ImGui.Text($"IsLoggedIn: {Plugin.IsLoggedIn}");
        ImGui.Text($"HomeWorld: {Plugin.HomeWorld}");
        ImGui.Text($"HomeDatacenter: {Plugin.HomeDatacenter}");
        ImGui.Text($"HomeRegion: {Plugin.HomeRegion}");
        ImGui.Text($"CurrentWorld: {Plugin.CurrentWorld}");
        ImGui.Text($"CurrentDatacenter: {Plugin.CurrentDatacenter}");
        ImGui.Text($"CurrentRegion: {Plugin.CurrentRegion}");

        ImGui.EndTabItem();
    }

    private void DrawWorldsTable(ImGuiTableFlags tableFlags)
    {
        if (!ImGui.BeginTabItem("Worlds")) return;

        if (ImGui.BeginTable("##WorldsTable", 3, tableFlags))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("World");
            ImGui.TableSetupColumn("Datacenter");
            ImGui.TableSetupColumn("Region");
            ImGui.TableHeadersRow();

            foreach (var (key, world) in _gameData.Worlds)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(world.Name);

                ImGui.TableNextColumn();
                if (_gameData.DataCenters.TryGetValue(world.DataCenterId, out var dc))
                {
                    ImGui.Text(dc.Name);
                    ImGui.TableNextColumn();
                    ImGui.Text(dc.Region);
                }
                else
                {
                    ImGui.TableNextColumn();
                    ImGui.Text("-");
                }
            }

            ImGui.EndTable();
        }

        ImGui.EndTabItem();
    }

    private void DrawZonesTable(ImGuiTableFlags tableFlags)
    {
        if (!ImGui.BeginTabItem("Zones")) return;

        if (ImGui.BeginTable("##ZonesTable", 3, tableFlags))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Name");
            ImGui.TableSetupColumn("Expansion");
            ImGui.TableSetupColumn("Territory ID");
            ImGui.TableHeadersRow();

            foreach (var (key, zone) in _gameData.Zones)
            {
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.Text(zone.Name.GetValueOrDefault("en", key));

                ImGui.TableNextColumn();
                ImGui.Text(_gameData.Expansions.GetValueOrDefault(zone.ExpansionId)?.Name.GetValueOrDefault("en", "") ?? "-");

                ImGui.TableNextColumn();
                if (_gameData.ZonesGame.TryGetValue(key, out var zg))
                    ImGui.Text($"{zg.Id}");
                else
                    ImGui.Text("-");
            }

            ImGui.EndTable();
        }

        ImGui.EndTabItem();
    }

    private void DrawMobsTable(ImGuiTableFlags tableFlags)
    {
        if (!ImGui.BeginTabItem("Mobs")) return;

        if (ImGui.BeginTable("##MobsTable", 4, tableFlags))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Name");
            ImGui.TableSetupColumn("Rank");
            ImGui.TableSetupColumn("Expansion");
            ImGui.TableSetupColumn("Zones");
            ImGui.TableHeadersRow();

            foreach (var (key, mob) in _gameData.Mobs)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(mob.Name.GetValueOrDefault("en", key));

                ImGui.TableNextColumn();
                ImGui.Text(mob.Rank);

                ImGui.TableNextColumn();
                ImGui.Text(_gameData.Expansions.GetValueOrDefault(mob.ExpansionId)?.Name.GetValueOrDefault("en", "") ?? "-");

                ImGui.TableNextColumn();
                ImGui.Text(mob.ZoneIds.Count.ToString());
            }

            ImGui.EndTable();
        }

        ImGui.EndTabItem();
    }

    private void DrawPoisTable(ImGuiTableFlags tableFlags)
    {
        if (!ImGui.BeginTabItem("POIs")) return;

        if (ImGui.BeginTable("##PoisTable", 6, tableFlags))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("Zone");
            ImGui.TableSetupColumn("ID");
            ImGui.TableSetupColumn("X");
            ImGui.TableSetupColumn("Y");
            ImGui.TableSetupColumn("Mobs");
            ImGui.TableSetupColumn("Action");
            ImGui.TableHeadersRow();

            foreach (var entry in _poiEntries)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.Text(entry.ZoneName);

                ImGui.TableNextColumn();
                ImGui.Text(entry.PointId.ToString());

                ImGui.TableNextColumn();
                ImGui.Text(entry.X.ToString());

                ImGui.TableNextColumn();
                ImGui.Text(entry.Y.ToString());

                ImGui.TableNextColumn();
                if (entry.Mobs.Count > 0)
                    ImGui.Text(string.Join(", ", entry.Mobs));
                else
                    ImGui.Text("-");

                ImGui.TableNextColumn();
                if (ImGui.SmallButton($"Show Flag##{entry.PointId}"))
                {
                    if (_gameData.ZonesGame.TryGetValue(entry.ZoneId, out var zg))
                    {
                        var mapPayload = MapFunctions.MakePayload(zg.Id, entry.X, entry.Y);
                        if (mapPayload != null)
                            Plugin.GameGui.OpenMapWithMapLink(mapPayload);
                        else
                            Plugin.PrintChat("Could not create map link.");
                    }
                    else
                    {
                        Plugin.PrintChat($"Territory ID is missing.");
                    }
                }
            }

            ImGui.EndTable();
        }

        ImGui.EndTabItem();
    }
}
