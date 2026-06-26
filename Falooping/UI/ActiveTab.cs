using System;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Falooping.Config;
using Falooping.Data;

namespace Falooping.UI;

public class ActiveTab : ITab
{
    private readonly Configuration _config;
    private readonly GameData _gameData;

    public string Name => "Active";

    public ActiveTab(Configuration config, GameData gameData)
    {
        _config = config;
        _gameData = gameData;
    }

    public void Draw()
    {
        var entries = Plugin.ActiveSpawns.ToArray();

        var tableFlags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg
            | ImGuiTableFlags.ScrollX | ImGuiTableFlags.ScrollY
            | ImGuiTableFlags.SizingFixedFit;

        if (ImGui.BeginTable("##ActiveTable", 4, tableFlags))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("World");
            ImGui.TableSetupColumn("Rank");
            ImGui.TableSetupColumn("Mob");
            ImGui.TableSetupColumn("Timer");
            ImGui.TableHeadersRow();

            var now = DateTime.UtcNow;

            foreach (var (key, info) in entries)
            {
                var parts = key.Split('|');
                if (parts.Length != 2) continue;

                var mobId = parts[0];
                var worldId = parts[1];

                if (!FilterUtil.ShouldDisplay(mobId, worldId, _gameData, _config))
                    continue;

                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.Text(info.WorldDisplayName);

                ImGui.TableNextColumn();
                ImGui.Text(info.Rank);

                ImGui.TableNextColumn();
                ImGui.Text(info.MobName);

                ImGui.TableNextColumn();
                var elapsed = now - info.SpawnedAt;
                var totalSeconds = (int)elapsed.TotalSeconds;
                var hours = totalSeconds / 3600;
                var minutes = totalSeconds % 3600 / 60;
                var seconds = totalSeconds % 60;

                var parts2 = new System.Collections.Generic.List<string>();
                if (hours > 0) parts2.Add($"{hours}h");
                if (minutes > 0 || hours > 0) parts2.Add($"{minutes}m");
                parts2.Add($"{seconds}s");
                ImGui.Text(string.Concat(parts2));
            }

            ImGui.EndTable();
        }
    }
}
