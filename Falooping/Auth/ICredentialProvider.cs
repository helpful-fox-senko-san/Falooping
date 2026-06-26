namespace Falooping.Auth;

public interface ICredentialProvider
{
    bool Disconnected { get; }
    string DataCenter { get; }
    string? Username { get; }
    string? Password { get; }
}
