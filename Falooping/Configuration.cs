using Dalamud.Configuration;
using Falooping.Config;
using System;
using System.Collections.Generic;

namespace Falooping;

[Serializable]
public class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 0;

    public bool Disconnected { get; set; } = true;
    public string? SessionId { get; set; } = null;
    public string? Username { get; set; } = null;
    public string? Password { get; set; } = null;

    public Dictionary<string, FilterScope> ExpansionFilters { get; set; } = new();
    public Dictionary<string, FilterScope> SsFilters { get; set; } = new();
    public Dictionary<string, FilterScope> FateFilters { get; set; } = new();

    public bool ReportUntrackedDeaths = false;

    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}
