using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.Json;
using Falooping.Processing;
using SocketIOClient;

namespace Falooping.Socket;

public class SocketClient : IDisposable
{
    private const string BaseUrl = "https://faloop.app";
    private const string SocketNamespace = "/legacy";
    private const string SocketPath = "/messaging/socket.io/";
    private readonly SocketEventProcessor _processor;
    private SocketIO? _socket;
    private TaskCompletionSource? _closeTcs;
    private bool _disposed;

    public SocketClient(SocketEventProcessor processor)
    {
        _processor = processor;
    }

    public bool IsConnected => _socket?.Connected ?? false;

    public async Task ConnectAsync(string sessionId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _socket?.Dispose();

        _closeTcs = new TaskCompletionSource();

        _socket = new SocketIO(new Uri($"{BaseUrl}{SocketNamespace}"), new SocketIOOptions
        {
            Path = SocketPath,
            EIO = SocketIOClient.Common.EngineIO.V4,
            Auth = new { sessionid = sessionId },
            Reconnection = false,
            ExtraHeaders = new Dictionary<string, string>
            {
                ["Origin"] = BaseUrl,
                ["Referer"] = $"{BaseUrl}/",
            },
        });

        _socket.OnDisconnected += (_, reason) =>
        {
            Plugin.Log.Warning("Socket disconnected: {Reason}", reason);
            _closeTcs?.TrySetResult();
        };

        _socket.OnError += (_, error) =>
        {
            Plugin.Log.Warning("Socket error: {Error}", error);
            _closeTcs?.TrySetResult();
        };

        _socket.On("message", response =>
        {
            var data = response.GetValue<JsonElement>(0);
            _processor.ProcessEvent(data);
            return Task.CompletedTask;
        });

        Notification.Trace(TraceType.Network, "Connecting to socket.io");
        await _socket.ConnectAsync();
        if (_socket.Connected)
            Notification.Trace(TraceType.Network, "Connected to socket.io");
    }

    public Task WaitForCloseAsync() =>
        _closeTcs?.Task ?? Task.CompletedTask;

    public async Task DisconnectAsync()
    {
        if (_socket != null)
            await _socket.DisconnectAsync();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _socket?.Dispose();
        _closeTcs?.TrySetResult();
    }
}
