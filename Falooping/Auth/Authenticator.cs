using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;

namespace Falooping.Auth;

public class Authenticator
{
    private const string BaseUrl = "https://faloop.app";
    private readonly HttpClient _http;
    private readonly ICredentialProvider _credentials;
    private readonly ISessionStore _sessionStore;
    private readonly TokenProvider _tokenProvider;

    public (string sessionId, string jwt)? Session { get; private set; }

    public Authenticator(HttpClient http, ICredentialProvider credentials, ISessionStore sessionStore, TokenProvider tokenProvider)
    {
        _http = http;
        _credentials = credentials;
        _sessionStore = sessionStore;
        _tokenProvider = tokenProvider;
    }

    public async Task<bool> TryAuthenticateAsync()
    {
        var sessionId = _sessionStore.Load();
        var jwt = _tokenProvider.Load();

        if (sessionId != null && jwt != null)
        {
            if (await TryReuseSessionAsync(sessionId, jwt))
                return true;

            _sessionStore.Save(null);
            _tokenProvider.Clear();

            var (newId, newToken) = await RefreshAsync(sessionId);
            if (newId != null && newToken != null)
            {
                SaveSession(newId, newToken);
                return true;
            }
        }
        else if (sessionId != null)
        {
            var (newId, newToken) = await RefreshAsync(sessionId);
            if (newId != null && newToken != null)
            {
                SaveSession(newId, newToken);
                return true;
            }

            _sessionStore.Save(null);
        }

        return await FullLoginAsync();
    }

    public async Task<bool> TryRefreshAsync()
    {
        if (Session == null)
            return false;
        var (sessionId, _) = Session.Value;

        var (newId, newToken) = await RefreshAsync(sessionId);
        if (newId != null && newToken != null)
        {
            SaveSession(newId, newToken);
            return true;
        }

        _sessionStore.Save(null);
        _tokenProvider.Clear();
        Session = null;
        return false;
    }

    private async Task<bool> TryReuseSessionAsync(string sessionId, string jwt)
    {
        var msg = new HttpRequestMessage(HttpMethod.Get, $"/api/app?sessionId={sessionId}");
        msg.Headers.Authorization = new AuthenticationHeaderValue("JWT", StripJwtPrefix(jwt));
        msg.Headers.TryAddWithoutValidation("Referer", $"{BaseUrl}/");
        var resp = await _http.SendAsync(msg);

        if (resp.IsSuccessStatusCode)
        {
            Session = (sessionId, jwt);
            return true;
        }

        var body = await resp.Content.ReadAsStringAsync();
        bool is401 = false;
        try
        {
            using var d = JsonDocument.Parse(body);
            is401 = d.RootElement.TryGetProperty("code", out var c) && c.GetInt32() == 401;
        }
        catch { }

        return !is401;
    }

    private async Task<(string? id, string? jwt)> RefreshAsync(string? sessionId)
    {
        var body = JsonSerializer.Serialize(new { sessionId });
        var resp = await _http.PostAsync("/api/auth/user/refresh",
            new StringContent(body, MediaTypeHeaderValue.Parse("application/json")));

        if (!resp.IsSuccessStatusCode)
            return (null, null);

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var data = doc.RootElement.GetProperty("data");
        var id = data.GetProperty("sessionId").GetString();
        var token = data.GetProperty("token").GetString();
        if (id == null || token == null)
            return (null, null);
        return (id, token);
    }

    private async Task<bool> FullLoginAsync()
    {
        var username = _credentials.Username;
        var password = _credentials.Password;
        if (username == null || password == null)
            return false;

        var (guestId, guestJwt) = await RefreshAsync(null);
        if (guestId == null || guestJwt == null)
        {
            Notification.Log(NotificationType.LoginFailed, "Guest refresh failed");
            return false;
        }

        var loginReq = JsonSerializer.Serialize(new
        {
            username,
            password,
            rememberMe = false,
            sessionId = guestId
        });

        var loginMsg = new HttpRequestMessage(HttpMethod.Post, "/api/auth/user/login")
        {
            Content = new StringContent(loginReq, MediaTypeHeaderValue.Parse("application/json"))
        };
        loginMsg.Headers.Authorization = new AuthenticationHeaderValue("JWT", StripJwtPrefix(guestJwt));
        loginMsg.Headers.TryAddWithoutValidation("Referer", $"{BaseUrl}/");
        var loginResp = await _http.SendAsync(loginMsg);

        if (!loginResp.IsSuccessStatusCode)
        {
            Notification.Log(NotificationType.LoginFailed, "Login failed");
            return false;
        }

        using var doc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync());
        var userSessionId = doc.RootElement.GetProperty("data").GetProperty("sessionId").GetString()!;
        var userToken = doc.RootElement.GetProperty("data").GetProperty("token").GetString()!;

        SaveSession(userSessionId, userToken);
        return true;
    }

    private void SaveSession(string sessionId, string jwt)
    {
        Session = (sessionId, jwt);
        _sessionStore.Save(sessionId);
        _tokenProvider.Save(jwt);
    }

    private static string StripJwtPrefix(string token) =>
        token.StartsWith("JWT ") ? token[4..] : token;
}
