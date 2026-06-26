namespace Falooping.Auth;

public class TokenProvider
{
    private string? _jwt;

    public string? Load() => _jwt;

    public void Save(string jwt) => _jwt = jwt;

    public void Clear() => _jwt = null;
}
