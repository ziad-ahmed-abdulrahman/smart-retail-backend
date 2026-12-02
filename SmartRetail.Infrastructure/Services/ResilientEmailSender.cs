using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartRetail.Application.Common.Settings;
using SmartRetail.Application.Interfaces.Services;

namespace SmartRetail.Infrastructure.Services
{
    /// <summary>
    /// Dispatches emails via the configured primary provider (Brevo by default) and automatically
    /// falls back to other configured providers when the primary provider rejects or fails transiently.
    /// </summary>
    public class ResilientEmailSender : IEmailSender
    {
        private readonly string _preferredSenderType;
        private readonly BrevoSettings _brevoSettings;
        private readonly GmailSettings _gmailSettings;
        private readonly SendGridSettings _sendGridSettings;
        private readonly SendViaBrevoSmtpAsync _brevoSender;
        private readonly SendViaGmailSmtpAsync _gmailSender;
        private readonly SendEmailViaSendGridAsync _sendGridSender;
        private readonly ILogger<ResilientEmailSender> _logger;

        public ResilientEmailSender(
            IConfiguration configuration,
            IOptions<BrevoSettings> brevoSettings,
            IOptions<GmailSettings> gmailSettings,
            IOptions<SendGridSettings> sendGridSettings,
            SendViaBrevoSmtpAsync brevoSender,
            SendViaGmailSmtpAsync gmailSender,
            SendEmailViaSendGridAsync sendGridSender,
            ILogger<ResilientEmailSender> logger)
        {
            _preferredSenderType = configuration["EmailSenderSettings:SenderType"] ?? "Brevo";
            _brevoSettings = brevoSettings.Value;
            _gmailSettings = gmailSettings.Value;
            _sendGridSettings = sendGridSettings.Value;
            _brevoSender = brevoSender;
            _gmailSender = gmailSender;
            _sendGridSender = sendGridSender;
            _logger = logger;
        }

        public async Task SendEmailAsync(string to, string subject, string body, IList<IFormFile>? attachments = null)
        {
            var providers = BuildProviderOrder();
            if (providers.Count == 0)
            {
                throw new InvalidOperationException("No email provider has valid credentials configured.");
            }

            var failures = new List<Exception>();

            foreach (var (name, sender) in providers)
            {
                try
                {
                    await sender.SendEmailAsync(to, subject, body, attachments);
                    if (failures.Count > 0)
                    {
                        _logger.LogWarning(
                            "Delivered email to {Recipient} using fallback provider {Provider} after primary provider failure.",
                            to, name);
                    }
                    return;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Email provider {Provider} failed for recipient {Recipient}.", name, to);
                    failures.Add(ex);
                }
            }

            throw new AggregateException("All configured email providers failed to deliver the email.", failures);
        }

        private List<(string Name, IEmailSender Sender)> BuildProviderOrder()
        {
            var candidates = new Dictionary<string, (bool Configured, IEmailSender Sender)>(StringComparer.OrdinalIgnoreCase)
            {
                ["Brevo"] = (IsConfigured(_brevoSettings.Host, _brevoSettings.Login, _brevoSettings.Password), _brevoSender),
                ["Gmail"] = (IsConfigured(_gmailSettings.Host, _gmailSettings.Email, _gmailSettings.Password), _gmailSender),
                ["SendGrid"] = (IsConfigured(_sendGridSettings.Email, _sendGridSettings.Password), _sendGridSender)
            };

            var ordered = new List<(string Name, IEmailSender Sender)>();

            void TryAdd(string key)
            {
                if (candidates.TryGetValue(key, out var entry) && entry.Configured && ordered.All(p => !string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)))
                {
                    ordered.Add((key, entry.Sender));
                }
            }

            TryAdd(_preferredSenderType);
            TryAdd("Brevo");
            TryAdd("Gmail");
            TryAdd("SendGrid");

            return ordered;
        }

        private static bool IsConfigured(params string?[] values)
            => values.All(v => !string.IsNullOrWhiteSpace(v) && !v.Trim().StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase));
    }
}
