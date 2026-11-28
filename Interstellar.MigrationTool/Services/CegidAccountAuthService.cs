using System;
using System.Collections.Generic;
using System.Configuration;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Interstellar.MigrationTool.Services
{
    /// <summary>Resposta do pedido de autorização de dispositivo (RFC 8628).</summary>
    public class DeviceAuthorization
    {
        public string DeviceCode { get; set; }
        public string UserCode { get; set; }
        public string VerificationUri { get; set; }
        public string VerificationUriComplete { get; set; }
        public int Interval { get; set; } = 5;
        public int ExpiresIn { get; set; }
    }

    public class CegidToken
    {
        public string AccessToken { get; set; }
        public string IdToken { get; set; }
        public string RefreshToken { get; set; }
        public int ExpiresIn { get; set; }
        public DateTime LeaseTime { get; set; } = DateTime.Now;
        public DateTime ValidUntil => LeaseTime.AddSeconds(ExpiresIn);

        /// <summary>Email / nome extraídos do id_token (sem validar assinatura — apenas para apresentação).</summary>
        public string Email { get; set; }
        public string DisplayName { get; set; }
    }

    public class CegidAuthException : Exception
    {
        public CegidAuthException(string message) : base(message) { }
    }

    /// <summary>
    /// Autenticação Cegid Account (Cegid Identity) pelo fluxo OAuth 2.0 "device authorization":
    /// abre o browser no endereço de verificação, o utilizador autentica-se aí (incluindo MFA/SSO)
    /// e a aplicação recolhe o token por polling. A aplicação nunca vê a password do utilizador.
    ///
    /// Configuração em App.config (appSettings): Cegid.IdentityServer, Cegid.ClientId,
    /// e Cegid.Scope. O client_id tem de ser o da ferramenta
    /// registada no portal de aplicações Cegid.
    /// </summary>
    public class CegidAccountAuthService : IDisposable
    {
        private readonly HttpClient _http = new HttpClient();
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public string IdentityServer { get; }
        public string ClientId { get; }
        public string Scope { get; }

        public CegidAccountAuthService()
        {
            IdentityServer = Setting("Cegid.IdentityServer", "https://id.cegid.cloud");
            ClientId = Setting("Cegid.ClientId", string.Empty);
            Scope = Setting("Cegid.Scope", "openid profile email offline_access");
        }

        private static string Setting(string key, string fallback)
        {
            var value = ConfigurationManager.AppSettings[key];
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId);

        private Uri Endpoint(string path) => new Uri(new Uri(IdentityServer), path);

        private Dictionary<string, string> BaseForm()
        {
            var form = new Dictionary<string, string> { ["client_id"] = ClientId };
            return form;
        }

        /// <summary>Pede o código de dispositivo e abre o browser no endereço de verificação.</summary>
        public async Task<DeviceAuthorization> StartAsync(bool openBrowser = true)
        {
            if (!IsConfigured)
                throw new CegidAuthException(
                    "Cegid Account não configurado: defina Cegid.ClientId " +
                    "em Interstellar.MigrationTool.exe.config.");

            var form = BaseForm();
            form["scope"] = Scope;

            var response = await _http.PostAsync(Endpoint("/connect/deviceauthorization"), new FormUrlEncodedContent(form));
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new CegidAuthException($"Pedido de autorização recusado ({(int)response.StatusCode}): {ErrorOf(body)}");

            var data = Parse(body);
            var device = new DeviceAuthorization
            {
                DeviceCode = Str(data, "device_code"),
                UserCode = Str(data, "user_code"),
                VerificationUri = Str(data, "verification_uri"),
                VerificationUriComplete = Str(data, "verification_uri_complete"),
                Interval = Math.Max(1, Int(data, "interval", 5)),
                ExpiresIn = Int(data, "expires_in", 300),
            };

            var url = !string.IsNullOrEmpty(device.VerificationUriComplete) ? device.VerificationUriComplete : device.VerificationUri;
            if (openBrowser && !string.IsNullOrEmpty(url) && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

            return device;
        }

        /// <summary>Faz polling do token até o utilizador concluir a autenticação no browser.</summary>
        public async Task<CegidToken> WaitForTokenAsync(DeviceAuthorization device, CancellationToken cancel)
        {
            int delay = device.Interval;
            var deadline = DateTime.Now.AddSeconds(device.ExpiresIn > 0 ? device.ExpiresIn : 300);

            while (!cancel.IsCancellationRequested && DateTime.Now < deadline)
            {
                var form = BaseForm();
                form["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code";
                form["device_code"] = device.DeviceCode;

                var response = await _http.PostAsync(Endpoint("/connect/token"), new FormUrlEncodedContent(form), cancel);
                var body = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                    return ToToken(Parse(body));

                var error = Str(Parse(body), "error");
                if (error == "authorization_pending")
                {
                    // continua a aguardar
                }
                else if (error == "slow_down")
                {
                    delay += 5;
                }
                else if (error == "access_denied")
                {
                    throw new CegidAuthException("Autenticação recusada pelo utilizador.");
                }
                else if (error == "expired_token")
                {
                    throw new CegidAuthException("O código expirou. Tente autenticar novamente.");
                }
                else
                {
                    throw new CegidAuthException($"Não foi possível obter autorização ({error}).");
                }

                await Task.Delay(TimeSpan.FromSeconds(delay), cancel);
            }

            if (cancel.IsCancellationRequested) throw new OperationCanceledException(cancel);
            throw new CegidAuthException("O código expirou. Tente autenticar novamente.");
        }

        /// <summary>Renova o token com o refresh_token (se existir).</summary>
        public async Task<CegidToken> RefreshAsync(CegidToken token)
        {
            if (token == null || string.IsNullOrEmpty(token.RefreshToken))
                throw new CegidAuthException("Sem refresh token.");

            var form = BaseForm();
            form["grant_type"] = "refresh_token";
            form["refresh_token"] = token.RefreshToken;

            var response = await _http.PostAsync(Endpoint("/connect/token"), new FormUrlEncodedContent(form));
            var body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new CegidAuthException($"Falha ao renovar a sessão: {ErrorOf(body)}");

            var renewed = ToToken(Parse(body));
            if (string.IsNullOrEmpty(renewed.RefreshToken)) renewed.RefreshToken = token.RefreshToken;
            return renewed;
        }

        /// <summary>
        /// Lista as subscrições activas do grupo configurado (appinstances, OData), com paginação.
        /// Renova o token se estiver prestes a expirar; o token actualizado é devolvido em <paramref name="token"/>.
        /// </summary>
        public async Task<List<Models.SubscriptionItem>> GetSubscriptionsAsync(CegidToken token, CancellationToken cancel)
        {
            if (token == null) throw new CegidAuthException("Sem sessão Cegid Account.");

            var apps = Setting("Cegid.AppsBaseAddress", "https://apps.lithium.primaverabss.com").TrimEnd('/');
            var group = Setting("Cegid.AppGroup", "rosepeople");
            var result = new List<Models.SubscriptionItem>();

            const int pageSize = 100;
            int pages = 1;
            for (int page = 0; page < pages; page++)
            {
                if (token.ValidUntil < DateTime.Now.AddMinutes(1) && !string.IsNullOrEmpty(token.RefreshToken))
                {
                    var renewed = await RefreshAsync(token);
                    token.AccessToken = renewed.AccessToken;
                    token.RefreshToken = renewed.RefreshToken;
                    token.ExpiresIn = renewed.ExpiresIn;
                    token.LeaseTime = renewed.LeaseTime;
                }

                var filter = Uri.EscapeDataString($"Group eq '{group.Replace("'", "''")}' and State eq 'Active'");
                var url = $"{apps}/api/v2/appinstances/odata?select=Description,Key,OrganizationKey,WorkspaceKey" +
                          $"&$filter={filter}&$top={pageSize}&$skip={pageSize * page}&$count=true";

                using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token.AccessToken);
                    request.Headers.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));

                    using (var response = await _http.SendAsync(request, cancel))
                    {
                        var body = await response.Content.ReadAsStringAsync();
                        if (!response.IsSuccessStatusCode)
                            throw new CegidAuthException($"Não foi possível obter as subscrições ({(int)response.StatusCode}).");

                        var data = Parse(body);
                        int count = Int(data, "@odata.count", 0);
                        pages = (int)Math.Ceiling(count / (double)pageSize);

                        if (data.TryGetValue("value", out var value) && value is System.Collections.IEnumerable items)
                        {
                            foreach (var raw in items)
                            {
                                if (!(raw is Dictionary<string, object> item)) continue;
                                var key = (Str(item, "key") ?? string.Empty).Trim();
                                var org = (Str(item, "organizationKey") ?? string.Empty).Trim();
                                var ws = (Str(item, "workspaceKey") ?? string.Empty).Trim();
                                result.Add(new Models.SubscriptionItem
                                {
                                    Key = key,
                                    OrganizationKey = org,
                                    WorkspaceKey = ws,
                                    Id = $"{ws}/{org}-{key}",
                                    Name = Str(item, "description") ?? key,
                                    Status = "Activa",
                                    Region = string.Empty,
                                });
                            }
                        }
                    }
                }
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        private CegidToken ToToken(Dictionary<string, object> data)
        {
            var token = new CegidToken
            {
                AccessToken = Str(data, "access_token"),
                IdToken = Str(data, "id_token"),
                RefreshToken = Str(data, "refresh_token"),
                ExpiresIn = Int(data, "expires_in", 3600),
            };

            var claims = DecodeJwtPayload(token.IdToken);
            if (claims != null)
            {
                token.Email = Str(claims, "email");
                token.DisplayName = Str(claims, "name");
                if (string.IsNullOrEmpty(token.DisplayName)) token.DisplayName = Str(claims, "preferred_username");
            }
            return token;
        }

        private Dictionary<string, object> DecodeJwtPayload(string jwt)
        {
            try
            {
                var parts = (jwt ?? string.Empty).Split('.');
                if (parts.Length < 2) return null;
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                return Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
            }
            catch (Exception)
            {
                return null;
            }
        }

        private Dictionary<string, object> Parse(string json)
        {
            try { return _json.Deserialize<Dictionary<string, object>>(json) ?? new Dictionary<string, object>(); }
            catch (Exception) { return new Dictionary<string, object>(); }
        }

        private string ErrorOf(string body)
        {
            var data = Parse(body);
            var error = Str(data, "error_description");
            return string.IsNullOrEmpty(error) ? Str(data, "error") : error;
        }

        private static string Str(Dictionary<string, object> data, string key)
            => data != null && data.TryGetValue(key, out var v) && v != null ? Convert.ToString(v) : null;

        private static int Int(Dictionary<string, object> data, string key, int fallback)
            => data != null && data.TryGetValue(key, out var v) && v != null && int.TryParse(Convert.ToString(v), out var i) ? i : fallback;

        public void Dispose() => _http.Dispose();
    }
}
