using System.Numerics;
using Dalamud.Bindings.ImGui;
using Falooping.Services;

namespace Falooping.UI;

public class LoginTab : ITab
{
    private readonly SessionService _sessionService;
    private readonly Configuration _configuration;

    private string _username;
    private string _password;

    public string Name => "Login";

    public LoginTab(SessionService sessionService, Configuration configuration)
    {
        _sessionService = sessionService;
        _configuration = configuration;

        _username = configuration.Username ?? string.Empty;
        _password = configuration.Password ?? string.Empty;
    }

    public void Draw()
    {
        var state = _sessionService.State;
        var (label, color) = GetStateDisplay(state);

        ImGui.TextColored(color, label);

        ImGui.Separator();

        ImGui.InputText("Username", ref _username, 256);
        ImGui.InputText("Password", ref _password, 256, ImGuiInputTextFlags.Password);

        var isRunning = state is not (ConnectionState.Disconnected or ConnectionState.LoginFailed or ConnectionState.Error);

        if (isRunning)
        {
            if (ImGui.Button("Disconnect"))
            {
                _configuration.Disconnected = true;
                _configuration.Save();
                _ = _sessionService.StopAsync();
            }
        }
        else
        {
            if (ImGui.Button("Connect"))
            {
                _configuration.Disconnected = false;
                if (_username.Length > 0 && _password.Length > 0)
                {
                    if (_username != _configuration.Username || _password != _configuration.Password)
                        _configuration.SessionId = null;
                    _configuration.Username = _username;
                    _configuration.Password = _password;
                }
                else
                {
                    _configuration.Username = null;
                    _configuration.Password = null;
                }
                _configuration.Save();
                _ = _sessionService.StartAsync();
                _sessionService.NotifyCredentialsUpdated();
            }
        }
    }

    private static (string, Vector4) GetStateDisplay(ConnectionState state) => state switch
    {
        ConnectionState.Disconnected => ("Disconnected", new Vector4(0.5f, 0.5f, 0.5f, 1f)),
        ConnectionState.WaitingForCredentials => ("Waiting for credentials", new Vector4(1f, 1f, 0f, 1f)),
        ConnectionState.Authenticating => ("Authenticating...", new Vector4(1f, 1f, 0f, 1f)),
        ConnectionState.FetchingData => ("Fetching data...", new Vector4(1f, 1f, 0f, 1f)),
        ConnectionState.Connecting => ("Connecting...", new Vector4(1f, 1f, 0f, 1f)),
        ConnectionState.Connected => ("Connected", new Vector4(0f, 1f, 0f, 1f)),
        ConnectionState.Reconnecting => ("Reconnecting...", new Vector4(1f, 0.65f, 0f, 1f)),
        ConnectionState.LoginFailed => ("Login Failed", new Vector4(1f, 0f, 0f, 1f)),
        ConnectionState.Error => ("Unknown Error", new Vector4(1f, 0f, 0f, 1f)),
        _ => ("Unknown", new Vector4(1f, 1f, 1f, 1f))
    };
}
