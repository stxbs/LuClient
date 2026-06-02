using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LuClient.Auth
{
    public sealed class MicrosoftMinecraftOAuth
    {
        private const string AuthorizationEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/authorize";
        private const string TokenEndpoint = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
        private const string XboxAuthEndpoint = "https://user.auth.xboxlive.com/user/authenticate";
        private const string XstsAuthEndpoint = "https://xsts.auth.xboxlive.com/xsts/authorize";
        private const string MinecraftAuthEndpoint = "https://api.minecraftservices.com/authentication/login_with_xbox";
        private const string MinecraftProfileEndpoint = "https://api.minecraftservices.com/minecraft/profile";
        private const string OAuthScope = "offline_access XboxLive.signin";

        private readonly HttpClient httpClient;

        public MicrosoftMinecraftOAuth(HttpClient httpClient)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        public async Task<MinecraftAccount> SignInAsync(string clientId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(clientId))
            {
                throw new ArgumentException("A Microsoft application client ID is required.", nameof(clientId));
            }

            using LocalBrowserCallback callback = LocalBrowserCallback.Start();
            string codeVerifier = CreateCodeVerifier();
            string state = CreateState();
            string authorizationUrl = BuildAuthorizationUrl(clientId, callback.RedirectUri, codeVerifier, state);

            OpenBrowser(authorizationUrl);

            BrowserCallbackResult callbackResult = await callback.WaitForResultAsync(cancellationToken).ConfigureAwait(false);

            if (!string.Equals(callbackResult.State, state, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The OAuth state value did not match.");
            }

            OAuthToken microsoftToken = await ExchangeAuthorizationCodeAsync(clientId, callback.RedirectUri, codeVerifier, callbackResult.Code, cancellationToken).ConfigureAwait(false);
            XboxToken xboxToken = await AuthenticateXboxLiveAsync(microsoftToken.AccessToken, cancellationToken).ConfigureAwait(false);
            XboxToken xstsToken = await AuthorizeXstsAsync(xboxToken.Token, cancellationToken).ConfigureAwait(false);
            OAuthToken minecraftToken = await AuthenticateMinecraftAsync(xstsToken.UserHash, xstsToken.Token, cancellationToken).ConfigureAwait(false);
            MinecraftProfile profile = await GetMinecraftProfileAsync(minecraftToken.AccessToken, cancellationToken).ConfigureAwait(false);

            return new MinecraftAccount(
                profile.Id,
                profile.Name,
                minecraftToken.AccessToken,
                microsoftToken.RefreshToken);
        }

        private static string BuildAuthorizationUrl(string clientId, string redirectUri, string codeVerifier, string state)
        {
            string codeChallenge = Base64Url(Sha256(codeVerifier));

            return AuthorizationEndpoint + "?" + Form(
                "client_id", clientId,
                "response_type", "code",
                "redirect_uri", redirectUri,
                "response_mode", "query",
                "scope", OAuthScope,
                "code_challenge", codeChallenge,
                "code_challenge_method", "S256",
                "state", state,
                "prompt", "select_account");
        }

        private async Task<OAuthToken> ExchangeAuthorizationCodeAsync(string clientId, string redirectUri, string codeVerifier, string code, CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await httpClient.PostAsync(TokenEndpoint, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = clientId,
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["code_verifier"] = codeVerifier,
                ["scope"] = OAuthScope
            }), cancellationToken).ConfigureAwait(false);

            string json = await ReadSuccessfulResponseAsync(response, cancellationToken).ConfigureAwait(false);

            return new OAuthToken(
                RequiredString(json, "access_token"),
                OptionalString(json, "refresh_token"));
        }

        private async Task<XboxToken> AuthenticateXboxLiveAsync(string microsoftAccessToken, CancellationToken cancellationToken)
        {
            string body = JsonSerializer.Serialize(new
            {
                Properties = new
                {
                    AuthMethod = "RPS",
                    SiteName = "user.auth.xboxlive.com",
                    RpsTicket = "d=" + microsoftAccessToken
                },
                RelyingParty = "http://auth.xboxlive.com",
                TokenType = "JWT"
            });

            string json = await PostJsonAsync(XboxAuthEndpoint, body, cancellationToken).ConfigureAwait(false);

            return new XboxToken(
                RequiredString(json, "Token"),
                RequiredNestedString(json, "DisplayClaims", "xui", "uhs"));
        }

        private async Task<XboxToken> AuthorizeXstsAsync(string xboxToken, CancellationToken cancellationToken)
        {
            string body = JsonSerializer.Serialize(new
            {
                Properties = new
                {
                    SandboxId = "RETAIL",
                    UserTokens = new[] { xboxToken }
                },
                RelyingParty = "rp://api.minecraftservices.com/",
                TokenType = "JWT"
            });

            string json = await PostJsonAsync(XstsAuthEndpoint, body, cancellationToken).ConfigureAwait(false);

            return new XboxToken(
                RequiredString(json, "Token"),
                RequiredNestedString(json, "DisplayClaims", "xui", "uhs"));
        }

        private async Task<OAuthToken> AuthenticateMinecraftAsync(string userHash, string xstsToken, CancellationToken cancellationToken)
        {
            string body = JsonSerializer.Serialize(new
            {
                identityToken = "XBL3.0 x=" + userHash + ";" + xstsToken
            });

            string json = await PostJsonAsync(MinecraftAuthEndpoint, body, cancellationToken).ConfigureAwait(false);

            return new OAuthToken(
                RequiredString(json, "access_token"),
                OptionalString(json, "refresh_token"));
        }

        private async Task<MinecraftProfile> GetMinecraftProfileAsync(string minecraftAccessToken, CancellationToken cancellationToken)
        {
            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, MinecraftProfileEndpoint);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", minecraftAccessToken);

            using HttpResponseMessage response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            string json = await ReadSuccessfulResponseAsync(response, cancellationToken).ConfigureAwait(false);

            return new MinecraftProfile(
                RequiredString(json, "id"),
                RequiredString(json, "name"));
        }

        private async Task<string> PostJsonAsync(string url, string json, CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await httpClient.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"), cancellationToken).ConfigureAwait(false);
            return await ReadSuccessfulResponseAsync(response, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<string> ReadSuccessfulResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(body);
            }

            return body;
        }

        private static void OpenBrowser(string url)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }

        private static string CreateCodeVerifier()
        {
            return Base64Url(RandomBytes(32));
        }

        private static string CreateState()
        {
            return Base64Url(RandomBytes(16));
        }

        private static byte[] RandomBytes(int length)
        {
            byte[] bytes = new byte[length];
            RandomNumberGenerator.Fill(bytes);
            return bytes;
        }

        private static byte[] Sha256(string value)
        {
            return SHA256.HashData(Encoding.ASCII.GetBytes(value));
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static string Form(params string[] values)
        {
            StringBuilder builder = new StringBuilder();

            for (int index = 0; index < values.Length; index += 2)
            {
                if (index > 0)
                {
                    builder.Append('&');
                }

                builder.Append(Uri.EscapeDataString(values[index]));
                builder.Append('=');
                builder.Append(Uri.EscapeDataString(values[index + 1]));
            }

            return builder.ToString();
        }

        private static string RequiredString(string json, string property)
        {
            string value = OptionalString(json, property);

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException("Missing required response property: " + property);
            }

            return value;
        }

        private static string OptionalString(string json, string property)
        {
            using JsonDocument document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String)
            {
                return string.Empty;
            }

            return value.GetString() ?? string.Empty;
        }

        private static string RequiredNestedString(string json, string objectProperty, string arrayProperty, string stringProperty)
        {
            using JsonDocument document = JsonDocument.Parse(json);

            JsonElement root = document.RootElement;
            JsonElement array = root.GetProperty(objectProperty).GetProperty(arrayProperty);

            if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() == 0)
            {
                throw new InvalidOperationException("Missing required nested response property: " + stringProperty);
            }

            return array[0].GetProperty(stringProperty).GetString() ?? string.Empty;
        }
    }

    public sealed record MinecraftAccount(
        string Id,
        string Username,
        string AccessToken,
        string RefreshToken);

    internal sealed record OAuthToken(
        string AccessToken,
        string RefreshToken);

    internal sealed record XboxToken(
        string Token,
        string UserHash);

    internal sealed record MinecraftProfile(
        string Id,
        string Name);

    internal sealed record BrowserCallbackResult(
        string Code,
        string State);

    internal sealed class LocalBrowserCallback : IDisposable
    {
        private readonly HttpListener listener;

        private LocalBrowserCallback(HttpListener listener, string redirectUri)
        {
            this.listener = listener;
            RedirectUri = redirectUri;
        }

        public string RedirectUri { get; }

        public static LocalBrowserCallback Start()
        {
            int port = FindFreePort();
            string redirectUri = "http://localhost:" + port + "/";
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add(redirectUri);
            listener.Start();
            return new LocalBrowserCallback(listener, redirectUri);
        }

        public async Task<BrowserCallbackResult> WaitForResultAsync(CancellationToken cancellationToken)
        {
            HttpListenerContext context = await listener.GetContextAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            Dictionary<string, string> query = ParseQuery(context.Request.Url?.Query ?? string.Empty);

            if (query.TryGetValue("error", out string? error))
            {
                WriteBrowserResponse(context, "LuClient sign-in failed. You can close this tab.");
                throw new InvalidOperationException(error);
            }

            if (!query.TryGetValue("code", out string? code) || string.IsNullOrWhiteSpace(code))
            {
                WriteBrowserResponse(context, "LuClient sign-in did not return a code. You can close this tab.");
                throw new InvalidOperationException("The OAuth callback did not include an authorization code.");
            }

            string state = query.TryGetValue("state", out string? returnedState) ? returnedState : string.Empty;
            WriteBrowserResponse(context, "LuClient sign-in complete. You can close this tab and return to the launcher.");
            return new BrowserCallbackResult(code, state);
        }

        public void Dispose()
        {
            listener.Stop();
            listener.Close();
        }

        private static int FindFreePort()
        {
            TcpListener tcpListener = new TcpListener(IPAddress.Loopback, 0);
            tcpListener.Start();
            int port = ((IPEndPoint)tcpListener.LocalEndpoint).Port;
            tcpListener.Stop();
            return port;
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            Dictionary<string, string> values = new Dictionary<string, string>();
            string trimmed = query.StartsWith("?") ? query.Substring(1) : query;

            foreach (string pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = pair.IndexOf('=');
                string key = separator >= 0 ? pair.Substring(0, separator) : pair;
                string value = separator >= 0 ? pair.Substring(separator + 1) : string.Empty;
                values[Uri.UnescapeDataString(key)] = Uri.UnescapeDataString(value);
            }

            return values;
        }

        private static void WriteBrowserResponse(HttpListenerContext context, string message)
        {
            byte[] bytes = Encoding.UTF8.GetBytes("<html><body style=\"font-family:Segoe UI,Arial\">" + WebUtility.HtmlEncode(message) + "</body></html>");
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.OutputStream.Close();
        }
    }
}
