using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using Falooping.Auth;
using Falooping.Data;
using Falooping.Processing;
using Falooping.Socket;

namespace Falooping.Services;

public class SessionService : IDisposable
{
    private const string BaseUrl = "https://faloop.app";

    private readonly HttpClient _http;
    private readonly Authenticator _authenticator;
    private readonly ICredentialProvider _credentials;
    private readonly ISessionStore _sessionStore;
    private readonly SocketClient _socket;
    private readonly AppDataProcessor _appProcessor;
    private readonly GameData _gameData;
    private readonly IDictionary<string, ActiveSpawnInfo> _activeSpawns;
    private CancellationTokenSource? _cts;

    private Task? _runTask;
    private volatile ConnectionState _state;
    private bool _disposed;
    private bool _credentialsNotified;
    private bool _reconnectWarningShown;
    private readonly SemaphoreSlim _credentialSignal = new(0);

    public ConnectionState State => _state;

    public SessionService(
        ICredentialProvider credentialProvider,
        ISessionStore sessionStore,
        GameData gameData,
        Configuration config,
        IDictionary<string, ActiveSpawnInfo> activeSpawns)
    {
        _credentials = credentialProvider;
        _sessionStore = sessionStore;
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (X11; Linux x86_64; rv:140.0) Gecko/20100101 Firefox/140.0");
        _http.DefaultRequestHeaders.Add("Accept", "application/json, text/plain, */*");
        _http.DefaultRequestHeaders.Add("Origin", BaseUrl);

        _appProcessor = new AppDataProcessor();
        _gameData = gameData;
        _activeSpawns = activeSpawns;
        var socketProcessor = new SocketEventProcessor(config, gameData, activeSpawns);
        _authenticator = new Authenticator(_http, credentialProvider, sessionStore);
        _socket = new SocketClient(socketProcessor);
    }

    public async Task StartAsync()
    {
        if (_disposed) return;
        if (_runTask is { IsCompleted: false }) return;

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        SetState(ConnectionState.Disconnected);
        _credentialsNotified = false;

        _runTask = Task.Run(() => RunAsync(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_runTask is not { IsCompleted: false }) return;

        _cts?.Cancel();

        await _socket.DisconnectAsync();

        try { await _runTask; } catch (OperationCanceledException) { }

        _runTask = null;
        SetState(ConnectionState.Disconnected);
    }

    public void NotifyCredentialsUpdated()
    {
        try { _credentialSignal.Release(); } catch (SemaphoreFullException) { }
    }

    public void NotifyDatacenterChanged()
    {
        _ = _socket.DisconnectAsync();
        NotifyCredentialsUpdated();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _cts?.Cancel();
        _socket.Dispose();
        _http.Dispose();
        _credentialSignal.Dispose();
        _cts?.Dispose();
    }

    private void SetState(ConnectionState value) => _state = value;

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!await WaitForCredentialsAsync(ct))
                    continue;

                SetState(ConnectionState.Authenticating);
                if (!await _authenticator.TryAuthenticateAsync())
                {
                    SetState(ConnectionState.LoginFailed);
                    Notification.Log(NotificationType.LoginFailed, "Authentication failed");
                    await WaitForCredentialsSignalAsync(ct);
                    continue;
                }

                SetState(ConnectionState.FetchingData);
                bool isLoggedIn = await FetchAppDataAsync(ct);

                if (!isLoggedIn)
                {
                    _sessionStore.Save(null);
                    Notification.Trace(TraceType.Network, "Session is not logged in, clearing saved session");
                    continue;
                }

                await SocketLoopAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                SetState(ConnectionState.Error);
                Notification.Log(NotificationType.ConnectError, $"Unexpected error: {ex.Message}");
                Notification.Trace(TraceType.Network, "Waiting to retry...");
                await Task.Delay(10_000, ct);
            }
        }
    }

    private async Task<bool> WaitForCredentialsAsync(CancellationToken ct)
    {
        if (_credentials.Disconnected)
        {
            Notification.Trace(TraceType.Network, "User requested disconnect - disabling credentials");
            SetState(ConnectionState.Disconnected);
            _credentialsNotified = false;
            await WaitForCredentialsSignalAsync(ct);
            return false;
        }

        if (string.IsNullOrEmpty(_credentials.DataCenter))
        {
            Notification.Trace(TraceType.Network, "No data center selected - disabling credentials");
            SetState(ConnectionState.Disconnected);
            _credentialsNotified = false;
            await WaitForCredentialsSignalAsync(ct);
            return false;
        }

        if (_credentials.Username != null && _credentials.Password != null)
        {
            _credentialsNotified = false;
            return true;
        }

        SetState(ConnectionState.WaitingForCredentials);
        if (!_credentialsNotified)
        {
            Notification.Log(NotificationType.AuthenticationFailed, "Credentials not provided");
            _credentialsNotified = true;
        }

        await WaitForCredentialsSignalAsync(ct);
        return false;
    }

    private async Task WaitForCredentialsSignalAsync(CancellationToken ct)
    {
        try
        {
            await _credentialSignal.WaitAsync(TimeSpan.FromSeconds(30), ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Timeout - loop will re-check credentials
        }
    }

    private async Task SocketLoopAsync(CancellationToken ct)
    {
        var firstAttempt = true;
        while (!ct.IsCancellationRequested)
        {
            _reconnectWarningShown = false;

            if (!firstAttempt)
            {
                SetState(ConnectionState.Reconnecting);
                await FetchDataCenterDataAsync(ct);
            }
            else
            {
                await FetchDataCenterDataAsync(ct);
            }
            firstAttempt = false;

            SetState(ConnectionState.Connecting);
            var session = _authenticator.Session;
            if (session == null) { return; }

            try
            {
                await _socket.ConnectAsync(session.Value.sessionId);
            }
            catch (Exception ex)
            {
                if (IsAuthError(ex.Message))
                {
                    Notification.Log(NotificationType.TokenRefreshFailed,
                        "Socket auth error, refreshing session");
                    if (!await _authenticator.TryRefreshAsync())
                    {
                        SetState(ConnectionState.LoginFailed);
                        return;
                    }
                    continue;
                }

                SetState(ConnectionState.Error);
                if (!_reconnectWarningShown)
                {
                    _reconnectWarningShown = true;
                    Notification.Log(NotificationType.ConnectError,
                        $"Socket connect failed: {ex.Message}");
                }
                else
                {
                    Plugin.Log.Warning("Socket connect failed: {Message}", ex.Message);
                }
                Notification.Trace(TraceType.Network, "Waiting to retry...");
                await Task.Delay(5_000, ct);
                continue;
            }

            SetState(ConnectionState.Connected);
            _reconnectWarningShown = false;
            await _socket.WaitForCloseAsync();
        }
    }

    private async Task<bool> FetchAppDataAsync(CancellationToken ct)
    {
        try
        {
            var session = _authenticator.Session;
            if (session == null) return false;
            Notification.Trace(TraceType.Network, "Fetching /api/app");
            var msg = new HttpRequestMessage(HttpMethod.Get, $"/api/app?sessionId={session.Value.sessionId}");
            msg.Headers.Authorization = new AuthenticationHeaderValue("JWT", StripJwtPrefix(session.Value.jwt));
            msg.Headers.TryAddWithoutValidation("Referer", $"{BaseUrl}/");
            var resp = await _http.SendAsync(msg, ct);

            if (!resp.IsSuccessStatusCode)
            {
                Notification.Trace(TraceType.Network, "Request for /api/app failed");
                return false;
            }

            Notification.Trace(TraceType.Network, "Request for /api/app completed");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return doc.RootElement.TryGetProperty("data", out var dataEl)
                && dataEl.TryGetProperty("session", out var sessionEl)
                && sessionEl.TryGetProperty("id", out var idEl)
                && idEl.ValueKind != JsonValueKind.Null;
        }
        catch (Exception ex)
        {
            Notification.Log(NotificationType.ConnectError, $"Failed to fetch app data: {ex.Message}");
            return false;
        }
    }

    private async Task FetchDataCenterDataAsync(CancellationToken ct)
    {
        try
        {
            var session = _authenticator.Session;
            if (session == null) return;
            var dc = _credentials.DataCenter;
            if (string.IsNullOrEmpty(dc)) return;
            Notification.Trace(TraceType.Network, $"Fetching /api/app/data-center/{dc}");
            var msg = new HttpRequestMessage(HttpMethod.Get, $"/api/app/data-center/{dc}");
            msg.Headers.Authorization = new AuthenticationHeaderValue("JWT", StripJwtPrefix(session.Value.jwt));
            msg.Headers.TryAddWithoutValidation("Referer", $"{BaseUrl}/");
            var resp = await _http.SendAsync(msg, ct);

            if (!resp.IsSuccessStatusCode)
            {
                Notification.Trace(TraceType.Network, $"Request for /api/app/data-center/{dc} failed");
                return;
            }

            Notification.Trace(TraceType.Network, $"Request for /api/app/data-center/{dc} completed");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var root = doc.RootElement;

            if (!root.TryGetProperty("data", out var dataEl)
                || !dataEl.TryGetProperty("status", out var statusEl)
                || !statusEl.TryGetProperty("spawns", out var spawnsEl))
                return;

            _activeSpawns.Clear();

            foreach (var spawn in spawnsEl.EnumerateArray())
            {
                var mobId = spawn.TryGetProperty("mobId2", out var m) ? m.GetString() ?? "" : "";
                var worldId = spawn.TryGetProperty("worldId2", out var w) ? w.GetString() ?? "" : "";

                if (string.IsNullOrEmpty(mobId) || string.IsNullOrEmpty(worldId))
                    continue;

                if (!_gameData.Mobs.ContainsKey(mobId))
                    continue;

                var zoneKey = spawn.TryGetProperty("zoneId2", out var z) ? z.GetString() : null;

                List<int>? poiIds = null;
                if (spawn.TryGetProperty("zonePoiIds", out var poiArr))
                {
                    poiIds = new List<int>();
                    foreach (var p in poiArr.EnumerateArray())
                        poiIds.Add(p.GetInt32());
                    if (poiIds.Count == 0) poiIds = null;
                }

                var timestamp = spawn.TryGetProperty("timestamp", out var ts) ? ts.GetString() : null;
                var spawnedAt = timestamp != null && DateTime.TryParse(timestamp, out var dt)
                    ? dt.ToUniversalTime()
                    : DateTime.UtcNow;

                var mobName = mobId;
                var rank = "?";
                if (_gameData.Mobs.TryGetValue(mobId, out var mob))
                {
                    mobName = mob.Name.GetValueOrDefault("en") ?? mobId;
                    rank = mob.Rank;
                }

                var worldName = _gameData.Worlds.TryGetValue(worldId, out var world)
                    ? world.Name
                    : worldId;

                _activeSpawns[$"{mobId}|{worldId}"] = new ActiveSpawnInfo(
                    MobName: mobName,
                    WorldDisplayName: worldName,
                    Rank: rank,
                    ZoneKey: zoneKey,
                    ZonePoiIds: poiIds,
                    ZonePoiId: null,
                    SpawnedAt: spawnedAt
                );
            }

            Notification.Trace(TraceType.Network, $"Received {_activeSpawns.Count} active spawns");
        }
        catch (Exception ex)
        {
            Notification.Log(NotificationType.ConnectError, $"Failed to fetch data-center data: {ex.Message}");
        }
    }

    private static bool IsAuthError(string message) =>
        message.Contains("auth", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("401", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("forbidden", StringComparison.OrdinalIgnoreCase);

    private static string StripJwtPrefix(string token) =>
        token.StartsWith("JWT ") ? token[4..] : token;
}
