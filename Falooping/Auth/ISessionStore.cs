namespace Falooping.Auth;

public interface ISessionStore
{
    string? Load();
    void Save(string? sessionId);
}
