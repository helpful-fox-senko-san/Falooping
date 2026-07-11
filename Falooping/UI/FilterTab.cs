using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Falooping.Config;
using Falooping.Data;

namespace Falooping.UI;

public class FilterTab : ITab
{
    private const string DefaultLanguage = "en";
    private const string FateRank = "F";
    private const string SsRank = "SS";

    // Each name maps to an enum entry in FilterScope
    private static readonly string[] ScopeNames = ["None", "Home World", "Home Datacenter", "Home Region"];

    private readonly Configuration _config;

    // Game data never changes, so we build our data once instead of filtering on every frame
    private sealed record ExpansionRow(string Id, string Name, string SComboId, bool HasSs, string SsComboId);
    private sealed record FateRow(string Id, string Name, string ExpansionName, string ComboId);

    private readonly List<ExpansionRow> _expansionRows;
    private readonly List<FateRow> _fateRows;

    public string Name => "Filter";

    public FilterTab(Configuration config, GameData gameData)
    {
        _config = config;

        var ssExpansions = gameData.Mobs.Values
            .Where(m => m.Rank == SsRank)
            .Select(m => m.ExpansionId)
            .ToHashSet();

        _expansionRows = gameData.Expansions.Values
            .OrderBy(e => e.Version)
            .Select(e => new ExpansionRow(
                e.Id,
                e.Name.GetValueOrDefault(DefaultLanguage, e.Id),
                $"##s_{e.Id}",
                ssExpansions.Contains(e.Id),
                $"##ss_{e.Id}"))
            .ToList();

        _fateRows = gameData.Mobs.Values
            .Where(m => m.Rank == FateRank)
            .Select(m => new FateRow(
                m.Id,
                m.Name.GetValueOrDefault(DefaultLanguage, m.Id),
                ResolveExpansionName(gameData, m.ExpansionId),
                $"##f_{m.Id}"))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string ResolveExpansionName(GameData gameData, string expansionId) =>
        gameData.Expansions.GetValueOrDefault(expansionId)?.Name.GetValueOrDefault(DefaultLanguage, expansionId)
        ?? expansionId;

    public void Draw()
    {
        var changed = false;

        DrawExpansionFilterTable(ref changed);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        DrawFateFilterTable(ref changed);

        if (changed)
            _config.Save();
    }

    private void DrawExpansionFilterTable(ref bool changed)
    {
        if (!ImGui.BeginTable("##expFilterTable", 3,
                ImGuiTableFlags.BordersV | ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.RowBg))
            return;

        ImGui.TableSetupColumn("Expansion", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("S Rank", ImGuiTableColumnFlags.WidthFixed, 150);
        ImGui.TableSetupColumn("SS Rank", ImGuiTableColumnFlags.WidthFixed, 150);

        ImGui.TableHeadersRow();

        foreach (var exp in _expansionRows)
        {
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.Text(exp.Name);

            ImGui.TableNextColumn();
            changed |= DrawScopeCombo(exp.SComboId, _config.ExpansionFilters, exp.Id);

            ImGui.TableNextColumn();
            if (exp.HasSs)
                changed |= DrawScopeCombo(exp.SsComboId, _config.SsFilters, exp.Id);
            else
                ImGui.Text("—");
        }

        ImGui.EndTable();
    }

    private void DrawFateFilterTable(ref bool changed)
    {
        if (!ImGui.BeginTable("##fateFilterTable", 3,
                ImGuiTableFlags.BordersV | ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.RowBg))
            return;

        ImGui.TableSetupColumn("FATE Boss", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Expansion", ImGuiTableColumnFlags.WidthFixed, 110);
        ImGui.TableSetupColumn("Filter", ImGuiTableColumnFlags.WidthFixed, 150);
        ImGui.TableHeadersRow();

        foreach (var fate in _fateRows)
        {
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            ImGui.Text(fate.Name);

            ImGui.TableNextColumn();
            ImGui.Text(fate.ExpansionName);

            ImGui.TableNextColumn();
            changed |= DrawScopeCombo(fate.ComboId, _config.FateFilters, fate.Id);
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
