using Dalamud.Bindings.ImGui;

namespace Falooping.UI;

public class SettingsTab : ITab
{
    private readonly Configuration _config;

    public string Name => "Settings";

    public SettingsTab(Configuration config)
    {
        _config = config;
    }

    public void Draw()
    {
        bool reportSnipes = _config.ReportUntrackedDeaths;

        if (ImGui.Checkbox("Print snipe deaths in chat", ref reportSnipes))
        {
            _config.ReportUntrackedDeaths = reportSnipes;
            _config.Save();
        }
    }
}
