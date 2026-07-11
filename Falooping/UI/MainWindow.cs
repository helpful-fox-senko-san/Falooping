using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Falooping.Data;
using Falooping.Services;
using Falooping.UI;

namespace Falooping;

public class MainWindow : Window
{
    private readonly List<ITab> _tabs;
    private string? _selectedTabName;

    public MainWindow(SessionService sessionService, Configuration configuration, GameData gameData)
        : base("Falooping")
    {
        _tabs =
        [
            new LoginTab(sessionService, configuration),
            new SettingsTab(configuration),
            new FilterTab(configuration, gameData),
            new ActiveTab(configuration, gameData),
            // new TrackerTab(),
            new DebugTab(gameData)
        ];

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(320, 140),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public void OpenTab(string name)
    {
        _selectedTabName = name;
    }

    public override void Draw()
    {
        if (ImGui.BeginTabBar("##FaloopingTabBar"))
        {
            foreach (var tab in _tabs)
            {
                if (ImGui.BeginTabItem(tab.Name))
                {
                    _selectedTabName = null;
                    tab.Draw();
                    ImGui.EndTabItem();
                }
            }

            ImGui.EndTabBar();
        }
    }
}
