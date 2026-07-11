using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Falooping.Data;
using Falooping.Services;

namespace Falooping.UI;

public class MainWindow : Window
{
    private readonly List<Tab> _tabs;

    public MainWindow(SessionService sessionService, Configuration configuration, GameData gameData)
        : base("Falooping")
    {
        _tabs = [
            new("Login", new(() => new LoginTab(sessionService, configuration))),
            new("Settings", new(() => new SettingsTab(configuration))),
            new("Filter", new(() => new FilterTab(configuration, gameData))),
            new("Active", new(() => new ActiveTab(configuration, gameData))),
            // new("Tracker", new(() => new TrackerTab())),
            new("Debug", new(() => new DebugTab(gameData)))
        ];

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(320, 140),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    private record Tab(string Name, Lazy<ITab> LazyTab);

    public override void Draw()
    {
        if (ImGui.BeginTabBar("##FaloopingTabBar"))
        {
            foreach (var tab in _tabs)
            {
                if (ImGui.BeginTabItem(tab.Name))
                {
                    tab.LazyTab.Value.Draw();
                    ImGui.EndTabItem();
                }
            }

            ImGui.EndTabBar();
        }
    }
}
