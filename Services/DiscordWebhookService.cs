using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using SignGuard.OpenMod.Models;

namespace SignGuard.OpenMod.Services
{
    public sealed class DiscordWebhookService : IDisposable
    {
        private readonly HttpClient m_HttpClient;
        private readonly CancellationTokenSource m_Cts = new CancellationTokenSource();
        private readonly Action<string> m_LogWarning;

        public DiscordWebhookService(Action<string> logWarning)
        {
            m_LogWarning = logWarning;
            m_HttpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(6)
            };
        }

        public void SendSignEvent(string webhookUrl, SignLogEntry entry)
        {
            if (string.IsNullOrWhiteSpace(webhookUrl) || entry == null || m_Cts.IsCancellationRequested)
                return;

            _ = Task.Run(() => SendInternalAsync(webhookUrl.Trim(), entry, m_Cts.Token));
        }

        private async Task SendInternalAsync(string webhookUrl, SignLogEntry entry, CancellationToken token)
        {
            try
            {
                (string title, int color, string summary) = BuildHeader(entry);
                string editorValue = FormatSteamIdentity(entry.PlayerName, entry.SteamId, "Console");
                string ownerValue = FormatSteamIdentity(entry.OwnerName, entry.OwnerSteamId, "Unclaimed");

                var fields = new List<object>
                {
                    new { name = "Edited By", value = Truncate(editorValue, 1024), inline = true },
                    new { name = "Sign Owner", value = Truncate(ownerValue, 1024), inline = true },
                    new { name = "Sign & Location", value = Truncate($"ID: **#{entry.SignSessionId}** • Item: `{entry.SignItemId}`\n`({entry.PositionX:F1}, {entry.PositionY:F1}, {entry.PositionZ:F1})`\nTP: `/signtp {entry.SignSessionId}`", 1024), inline = true }
                };

                if (!string.IsNullOrEmpty(entry.MatchedRule))
                {
                    fields.Add(new { name = "Matched Rules", value = Truncate($"`{SanitizeInline(entry.MatchedRule)}` ({entry.ActionTaken})", 1024), inline = false });
                }

                fields.Add(new { name = "Previous Text", value = FormatCodeBlock(entry.OldText), inline = false });
                fields.Add(new { name = entry.ActionTaken == "StaffEdit" ? "Updated Text" : "Submitted Text", value = FormatCodeBlock(entry.NewText), inline = false });

                if ((entry.ActionTaken == "Censor" || entry.ActionTaken == "Clear") &&
                    !string.Equals(entry.AppliedText, entry.NewText, StringComparison.Ordinal))
                {
                    fields.Add(new { name = "Applied Sign Text", value = FormatCodeBlock(entry.AppliedText), inline = false });
                }

                var payload = new
                {
                    allowed_mentions = new { parse = Array.Empty<string>() },
                    embeds = new[]
                    {
                        new
                        {
                            author = new { name = "SignGuard • Unturned Sign Audit" },
                            title = Truncate(title, 256),
                            description = Truncate(summary, 4096),
                            color,
                            fields,
                            footer = new { text = Truncate($"SignGuard • /signtp {entry.SignSessionId}", 2048) },
                            timestamp = entry.TimestampUtc
                        }
                    }
                };

                string json = JsonConvert.SerializeObject(payload);
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using HttpResponseMessage response = await m_HttpClient.PostAsync(webhookUrl, content, token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    m_LogWarning($"Discord webhook returned HTTP {(int)response.StatusCode}.");
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                m_LogWarning($"Discord webhook delivery failed: {ex.Message}");
            }
        }

        private static (string Title, int Color, string Summary) BuildHeader(SignLogEntry entry)
        {
            string safeName = SanitizeInline(entry.PlayerName);
            string ruleSuffix = string.IsNullOrEmpty(entry.MatchedRule)
                ? string.Empty
                : $" — Blocked: `{SanitizeInline(entry.MatchedRule)}`";

            return entry.ActionTaken switch
            {
                "Block" => ("🚫 Sign Edit Blocked", 15548997, $"**{safeName}** had a sign edit blocked{ruleSuffix}."),
                "Censor" => ("✂️ Sign Text Censored", 16753920, $"**{safeName}** had prohibited text censored on sign **#{entry.SignSessionId}**{ruleSuffix}."),
                "Clear" => ("🧹 Sign Text Cleared", 15548997, $"**{safeName}** had sign **#{entry.SignSessionId}** cleared{ruleSuffix}."),
                "StaffEdit" => ("✏️ Staff Sign Edit", 10181046, $"**{safeName}** edited sign **#{entry.SignSessionId}** via `/signedit`."),
                _ => ("📝 Sign Updated", 3066993, $"**{safeName}** updated sign **#{entry.SignSessionId}**.")
            };
        }

        private static string FormatSteamIdentity(string name, string steamId, string zeroLabel)
        {
            if (string.IsNullOrEmpty(steamId) || steamId == "0")
                return $"`{zeroLabel}`";

            string displayName = string.IsNullOrWhiteSpace(name) ? steamId : SanitizeInline(name);
            return $"**[{displayName}](https://steamcommunity.com/profiles/{steamId})**\n`{steamId}`";
        }

        private static string FormatCodeBlock(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "*(empty)*";

            string safe = text.Replace("```", "`\u200B``");
            return "```\n" + Truncate(safe, 900) + "\n```";
        }

        private static string SanitizeInline(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            return text.Replace("`", "'").Replace("[", "(").Replace("]", ")");
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
                return value ?? string.Empty;

            return value.Substring(0, maxLength - 3) + "...";
        }

        public void Dispose()
        {
            if (!m_Cts.IsCancellationRequested)
                m_Cts.Cancel();

            m_Cts.Dispose();
            m_HttpClient.Dispose();
        }
    }
}
