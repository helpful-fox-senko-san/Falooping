namespace Falooping;

public enum ConnectionState
{
    Disconnected,
    WaitingForCredentials,
    Authenticating,
    FetchingData,
    Connecting,
    Connected,
    Reconnecting,
    LoginFailed,
    Error
}
