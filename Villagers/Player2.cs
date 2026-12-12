using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    // One transport per local world. No cloud login, game references or arbitrary URLs.
    internal sealed class Player2 : IDisposable
    {
        internal const string GameId = "01a26a99-9db0-7223-b598-94937aa87728";
        readonly HttpClient client;
        readonly Func<int> readPort;
        int healthyPort;
        long next;
        internal int Heartbeats { get; private set; }
        internal bool Ready => healthyPort != 0;
        internal int Port => Ready && readPort() == healthyPort ? healthyPort : 0;
        internal bool Due(long now) => now >= next;

        internal Player2(HttpMessageHandler handler = null, Func<int> port = null)
        {
            readPort = port ?? DesktopPort;
            client = new HttpClient(handler ?? new HttpClientHandler {
                UseProxy = false, AllowAutoRedirect = false, UseCookies = false
            }) { MaxResponseContentBufferSize = 32768, Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.Add("player2-game-key", GameId);
        }

        static int DesktopPort()
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "game.player2.client", "api.port");
            return int.TryParse(File.ReadAllText(path).Trim(), out int port) ? port : 0;
        }

        async Task<JsonDocument> Send(HttpRequestMessage request, CancellationToken token)
        {
            using var response = await client.SendAsync(request, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        }

        // Called serially from the client tick. Missed beats never accumulate.
        internal async Task<bool> Heartbeat(long now)
        {
            if (!Due(now)) return Ready;
            next = now + 60000;
            healthyPort = 0;
            try
            {
                int port = readPort();
                if (port < 1024 || port > 65535) return false;
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/v1/health");
                using var data = await Send(request, timeout.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(data.RootElement.GetProperty("client_version").GetString())) return false;
                healthyPort = port;
                Heartbeats++;
                return true;
            }
            catch (Exception) { return false; }
        }

        // Society Sim owns the prompts and validates the answers. Constrain only
        // the JSON shape. The model still has to supply an actual quotation.
        internal static object Format(bool review) => new {
            type = "json_schema",
            json_schema = new {
                name = review ? "review" : "spoken",
                strict = true,
                schema = new {
                    type = "object",
                    additionalProperties = false,
                    required = review ? new[] { "supported", "useAccount", "quote" } : new[] { "choice", "line" },
                    properties = review ? (object)new {
                        supported = new { type = "boolean" },
                        useAccount = new { type = "boolean" },
                        quote = new { type = "string" }
                    } : new {
                        choice = new { type = "integer" },
                        line = new { type = "string" }
                    }
                }
            }
        };

        internal async Task<string> Ask(JsonElement messages, bool review = false)
        {
            try
            {
                int port = healthyPort;
                if (port == 0 || port != readPort()) return null;
                using var request = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/v1/chat/completions");
                request.Content = new StringContent(JsonSerializer.Serialize(new {
                    // Use the simulation's factual dialogue sampling setting for both passes.
                    messages, stream = false, temperature = 0, max_tokens = 384, response_format = Format(review)
                }), Encoding.UTF8, "application/json");
                using var data = await Send(request, CancellationToken.None).ConfigureAwait(false);
                var text = data.RootElement.GetProperty("choices")[0].GetProperty("message")
                    .GetProperty("content").GetString()?.Trim();
                // Structured model responses are parsed by Society Sim, never displayed directly.
                return string.IsNullOrEmpty(text) || text.Length > 4096 ? null : text;
            }
            catch (Exception) { return null; }
        }

        // Render only after Society Sim has checked the original quotation. Leave
        // saved observations and future retrieval in their original language.
        internal static string DisplayLine(string line, Func<string, string> translate)
        {
            if (!SafeLine(line)) return null;
            var displayed = Regex.Replace(line, @"(?<![\w:/-])game:((?:grain|flour)-[a-z0-9-]+)(?![\w:/-])", match =>
            {
                var key = "item-" + match.Groups[1].Value;
                var name = translate(key);
                return name != key && SafeLine(name) ? name : match.Value;
            });
            return SafeLine(displayed) && !displayed.Contains("game:", StringComparison.OrdinalIgnoreCase)
                && !displayed.Contains("npc/", StringComparison.OrdinalIgnoreCase) ? displayed : null;
        }

        internal static bool SafeLine(string text) =>
            !string.IsNullOrWhiteSpace(text) && text.Length <= 420 && text[0] is not ('/' or '.') &&
            !text.Any(c => char.IsControl(c) || c is '<' or '>' or '&' ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format);

        public void Dispose() => client.Dispose();
    }
}
