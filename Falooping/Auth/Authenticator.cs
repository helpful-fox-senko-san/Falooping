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

    public (string sessionId, string jwt)? Session { get; private set; }

    public Authenticator(HttpClient http, ICredentialProvider credentials, ISessionStore sessionStore)
    {
        _http = http;
        _credentials = credentials;
        _sessionStore = sessionStore;
    }

    public async Task<bool> TryAuthenticateAsync()
    {
        var sessionId = _sessionStore.Load();

        if (sessionId != null)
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
        Session = null;
        return false;
    }

    private async Task<(string? id, string? jwt)> RefreshAsync(string? sessionId)
    {
        var body = JsonSerializer.Serialize(new { sessionId });
        Notification.Trace(TraceType.Network, "Requesting /api/auth/user/refresh");
        var resp = await _http.PostAsync("/api/auth/user/refresh",
            new StringContent(body, MediaTypeHeaderValue.Parse("application/json")));

        if (!resp.IsSuccessStatusCode)
        {
            Notification.Trace(TraceType.Network, "Request for /api/auth/user/refresh failed");
            return (null, null);
        }

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var data = doc.RootElement.GetProperty("data");
        var id = data.GetProperty("sessionId").GetString();
        var token = data.GetProperty("token").GetString();
        if (id == null || token == null)
            return (null, null);
        Notification.Trace(TraceType.Network, "Obtained tokens via refresh");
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

        Notification.Trace(TraceType.Network, "Logging in /api/auth/user/login");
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
        Notification.Trace(TraceType.Network, "Obtained tokens via login");

        SaveSession(userSessionId, userToken);
        return true;
    }

    private void SaveSession(string sessionId, string jwt)
    {
        Session = (sessionId, jwt);
        _sessionStore.Save(sessionId);
    }

    private static string StripJwtPrefix(string token) =>
        token.StartsWith("JWT ") ? token[4..] : token;
}
