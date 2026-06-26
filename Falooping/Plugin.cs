using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Command;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin.Services;
using Falooping.Auth;
using Falooping.Data;
using Falooping.Services;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;

namespace Falooping;

public sealed class Plugin : IDalamudPlugin, ICredentialProvider, ISessionStore
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static ICondition Condition { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IObjectTable ObjectTable { get; private set; } = null!;
    internal static IPlayerCharacter? LocalPlayer => ObjectTable.LocalPlayer;

    public static string HomeWorld { get; private set; } = "";
    public static string HomeDatacenter { get; private set; } = "";
    public static string HomeRegion { get; private set; } = "";
    public static string CurrentWorld { get; private set; } = "";
    public static string CurrentDatacenter { get; private set; } = "";
    public static string CurrentRegion { get; private set; } = "";

    public static bool IsLoggedIn { get; private set; } = false;

    private static DalamudLinkPayload? _chatLinkPayload;

    public void HandleWorldChange()
    {
        Framework.RunOnFrameworkThread(() => {
            var localPlayer = LocalPlayer;
            string oldDatacenter = HomeDatacenter;
            HomeDatacenter = "";
            HomeRegion = "";
            CurrentDatacenter = "";
            CurrentRegion = "";
            if (localPlayer == null)
            {
                HomeWorld = "";
                CurrentWorld = "";
                IsLoggedIn = false;
                return;
            }
            HomeWorld = localPlayer.HomeWorld.Value.Name.ToString().ToLowerInvariant();
            CurrentWorld = localPlayer.CurrentWorld.Value.Name.ToString().ToLowerInvariant();
            IsLoggedIn = true;
            if (GameData.WorldByName.TryGetValue(HomeWorld, out var homeWorld))
            {
                if (GameData.DataCenters.ContainsKey(homeWorld.DataCenter.Id))
                    HomeDatacenter = homeWorld.DataCenter.Id;
                if (GameData.Regions.Contains(new Region(homeWorld.Region)))
                    HomeRegion = homeWorld.Region;
            }
            if (GameData.WorldByName.TryGetValue(CurrentWorld, out var currentWorld))
            {
                if (GameData.DataCenters.ContainsKey(currentWorld.DataCenter.Id))
                    CurrentDatacenter = currentWorld.DataCenter.Id;
                if (GameData.Regions.Contains(new Region(currentWorld.Region)))
                    CurrentRegion = currentWorld.Region;
            }
            if (oldDatacenter != HomeDatacenter)
                SessionService.NotifyDatacenterChanged();
        });
    }

    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        // A zone transfer is potentially a world transfer
        if (flag.HasFlag(ConditionFlag.BetweenAreas51) && value == false)
            HandleWorldChange();
    }

    private void OnLogin()
    {
        HandleWorldChange();
    }

    private void OnLogout(int type, int code)
    {
        IsLoggedIn = false;
        HomeWorld = "";
        HomeDatacenter = "";
        HomeRegion = "";
        CurrentWorld = "";
        CurrentDatacenter = "";
        CurrentRegion = "";
        SessionService.NotifyDatacenterChanged();
    }

    public static ConcurrentDictionary<string, ActiveSpawnInfo> ActiveSpawns { get; }
        = new(StringComparer.OrdinalIgnoreCase);

    private const string CommandName = "/falooping";

    public readonly WindowSystem WindowSystem = new("Falooping");
    public readonly SessionService SessionService;
    public readonly MainWindow MainWindow;
    public readonly Configuration Configuration;
    public readonly GameData GameData;
    public readonly TestEventService TestEventService;

    bool ICredentialProvider.Disconnected => Configuration.Disconnected;
    string ICredentialProvider.DataCenter => HomeDatacenter;
    string? ICredentialProvider.Username => Configuration.Username;
    string? ICredentialProvider.Password => Configuration.Password;

    string? ISessionStore.Load() => Configuration.SessionId;

    void ISessionStore.Save(string? sessionId)
    {
        Configuration.SessionId = sessionId;
        Configuration.Save();
    }

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        Configuration = pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        var dataDir = Path.Combine(PluginInterface.AssemblyLocation.Directory?.FullName!, "Resources", "data");
        GameData = new GameData(dataDir);

        var testEventsPath = Path.Combine(PluginInterface.AssemblyLocation.Directory?.FullName!, "Resources", "test_events.txt");
        TestEventService = new TestEventService(testEventsPath, GameData, Configuration, ActiveSpawns);

        HandleWorldChange();

        var tokenProvider = new TokenProvider();
        SessionService = new SessionService(tokenProvider, this, this, GameData, Configuration, ActiveSpawns);
        MainWindow = new MainWindow(SessionService, Configuration, GameData);

        WindowSystem.AddWindow(MainWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Toggle the Falooping main window"
        });

        _chatLinkPayload = ChatGui.AddChatLinkHandler(100, OnChatLinkClicked);

        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi += ToggleMainUi;

        ClientState.Login += OnLogin;
        ClientState.Logout += OnLogout;
        // Look for the world visit chat message
        Condition.ConditionChange += OnConditionChange;

        if (!Configuration.Disconnected)
            _ = SessionService.StartAsync();
    }

    public void Dispose()
    {
        SessionService.Dispose();

        ClientState.Login -= OnLogin;
        ClientState.Logout -= OnLogout;
        Condition.ConditionChange += OnConditionChange;

        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleMainUi;
        WindowSystem.RemoveAllWindows();
        CommandManager.RemoveHandler(CommandName);
        ChatGui.RemoveChatLinkHandler(100);
    }

    private void OnCommand(string command, string args)
    {
        if (args.Trim().Equals("test", System.StringComparison.OrdinalIgnoreCase))
        {
            Task.Run(() => TestEventService.RunAsync(CancellationToken.None));
            return;
        }

        MainWindow.IsOpen = !MainWindow.IsOpen;
    }

    private static void OnChatLinkClicked(uint commandId, SeString args)
    {
        if (!CommandManager.ProcessCommand($"/lifestream {args.TextValue}"))
            ChatGui.PrintError("Lifestream is not available.");
    }

    // 42 = green
    // 35 = blue
    // 26 = yellow
    // 12 = red
    internal static void PrintChat(SeString message, ushort color = 0, string? prefix = null)
    {
        var sb = new SeStringBuilder();
        if (color > 0) sb.AddUiForeground(color);
        if (prefix == null)
        {
            sb.AddText("[Falooping] ");
        }
        else
        {
            sb.AddText($" {(char)Dalamud.Game.Text.SeIconChar.ArrowRight} ");
            if (_chatLinkPayload != null)
            {
                sb.AddText("[");
                sb.Add(_chatLinkPayload);
                sb.AddText(prefix);
                sb.Add(RawPayload.LinkTerminator);
                sb.AddText("] ");
            }
            else
            {
                sb.AddText($"[{prefix}] ");
            }
        }
        if (color > 0) sb.AddUiForegroundOff();
        if (color > 0) sb.AddUiForeground((ushort)(color - 2));
        if (color > 0) sb.AddItalicsOn();
        sb.Append(message);
        if (color > 0) sb.AddItalicsOff();
        if (color > 0) sb.AddUiForegroundOff();
        ChatGui.Print(sb.BuiltString);
    }

    public void ToggleConfigUi()
    {
        MainWindow.IsOpen = !MainWindow.IsOpen;
    }

    public void ToggleMainUi()
    {
        MainWindow.IsOpen = !MainWindow.IsOpen;
    }
}
