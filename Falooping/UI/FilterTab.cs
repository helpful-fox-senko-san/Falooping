using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Falooping.Config;
using Falooping.Data;

namespace Falooping.UI;

public class FilterTab : ITab
{
    private static readonly string[] ScopeNames = ["None", "Home World", "Home Datacenter", "Home Region"];

    private readonly Configuration _config;
    private readonly GameData _gameData;
    private readonly HashSet<string> _ssExpansions;

    public string Name => "Filter";

    public FilterTab(Configuration config, GameData gameData)
    {
        _config = config;
        _gameData = gameData;
        _ssExpansions = _gameData.Mobs.Values
            .Where(m => m.Rank == "SS")
            .Select(m => m.ExpansionId)
            .ToHashSet();
    }

    public void Draw()
    {
        var changed = false;

        DrawExpansionFilterTable(ref changed);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        DrawFFilterTable(ref changed);

        if (changed)
            _config.Save();
    }

    private void DrawExpansionFilterTable(ref bool changed)
    {
        var colCount = _ssExpansions.Count > 0 ? 3 : 2;

        if (!ImGui.BeginTable("##expFilterTable", colCount,
                ImGuiTableFlags.BordersV | ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.RowBg))
            return;

        ImGui.TableSetupColumn("Expansion", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("S Rank", ImGuiTableColumnFlags.WidthFixed, 150);

        if (_ssExpansions.Count > 0)
            ImGui.TableSetupColumn("SS Rank", ImGuiTableColumnFlags.WidthFixed, 150);

        ImGui.TableHeadersRow();

        var expansions = _gameData.Expansions.Values
            .OrderBy(e => e.Version)
            .ToList();

        foreach (var exp in expansions)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Text(exp.Name.GetValueOrDefault("en", exp.Id));

            ImGui.TableNextColumn();
            if (DrawScopeCombo($"##s_{exp.Id}", _config.ExpansionFilters, exp.Id))
                changed = true;

            if (_ssExpansions.Count > 0)
            {
                ImGui.TableNextColumn();
                if (_ssExpansions.Contains(exp.Id))
                {
                    if (DrawScopeCombo($"##ss_{exp.Id}", _config.SsFilters, exp.Id))
                        changed = true;
                }
                else
                {
                    ImGui.Text("—");
                }
            }
        }

        ImGui.EndTable();
    }

    private void DrawFFilterTable(ref bool changed)
    {
        if (!ImGui.BeginTable("##fFilterTable", 3,
                ImGuiTableFlags.BordersV | ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.RowBg))
            return;

        ImGui.TableSetupColumn("FATE Boss", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Expansion", ImGuiTableColumnFlags.WidthFixed, 110);
        ImGui.TableSetupColumn("Filter", ImGuiTableColumnFlags.WidthFixed, 150);
        ImGui.TableHeadersRow();

        var fates = _gameData.Mobs.Values
            .Where(m => m.Rank == "F")
            .OrderBy(m => m.Name.GetValueOrDefault("en", m.Id))
            .ToList();

        foreach (var fate in fates)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Text(fate.Name.GetValueOrDefault("en", fate.Id));

            ImGui.TableNextColumn();
            var expName = _gameData.Expansions.GetValueOrDefault(fate.ExpansionId)?.Name
                .GetValueOrDefault("en", fate.ExpansionId) ?? fate.ExpansionId;
            ImGui.Text(expName);

            ImGui.TableNextColumn();
            if (DrawScopeCombo($"##f_{fate.Id}", _config.FateFilters, fate.Id))
                changed = true;
        }

        ImGui.EndTable();
    }

    private static bool DrawScopeCombo(string id, Dictionary<string, FilterScope> dict, string key)
    {
        if (!dict.TryGetValue(key, out var scope))
            scope = FilterScope.Datacenter;

        var current = (int)scope;

        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);

        if (!ImGui.BeginCombo(id, ScopeNames[current]))
            return false;

        for (var i = 0; i < ScopeNames.Length; i++)
        {
            var isSelected = current == i;
            if (ImGui.Selectable(ScopeNames[i], isSelected))
            {
                dict[key] = (FilterScope)i;
                current = i;
            }

            if (isSelected)
                ImGui.SetItemDefaultFocus();
        }

        ImGui.EndCombo();
        return current != (int)scope;
    }
}
