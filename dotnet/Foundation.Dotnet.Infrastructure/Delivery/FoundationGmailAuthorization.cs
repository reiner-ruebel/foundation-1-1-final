using System.Text.Json;
using Foundation.Dotnet.Application.Delivery;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Gmail.v1;

namespace Foundation.Dotnet.Infrastructure.Delivery;

/// <summary>Explicit interactive setup only. Normal mail delivery never opens a browser.</summary>
public sealed class FoundationGmailAuthorization
{
    private readonly ICodeReceiver? codeReceiver;
    private readonly Google.Apis.Http.IHttpClientFactory? httpClientFactory;
    public FoundationGmailAuthorization() { }
    internal FoundationGmailAuthorization(ICodeReceiver codeReceiver, Google.Apis.Http.IHttpClientFactory httpClientFactory)
    { this.codeReceiver = codeReceiver; this.httpClientFactory = httpClientFactory; }

    public static FoundationGmailDeliveryOptions ParseDesktopClient(string json, string sender)
    {
        try
        {
            if (json.Length > 64 * 1024) throw new InvalidOperationException();
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.EnumerateObject().Count(p => p.Name == "installed") != 1 || root.TryGetProperty("web", out _))
                throw new InvalidOperationException();
            var client = root.GetProperty("installed");
            if (client.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1))
                throw new InvalidOperationException();
            var options = new FoundationGmailDeliveryOptions
            {
                FromAddress = sender, FromName = "Portal Support",
                ClientId = client.GetProperty("client_id").GetString()!,
                ClientSecret = client.GetProperty("client_secret").GetString()!,
                RefreshToken = "pending-interactive-authorization"
            };
            if (FoundationGmailDeliveryService.ValidateOptions(options).Count != 0 ||
                !options.ClientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) ||
                options.ClientId.Any(char.IsWhiteSpace) || options.ClientSecret.Any(char.IsControl))
                throw new InvalidOperationException();
            // Never take authentication endpoints from an imported client document.
            options.RefreshToken = string.Empty;
            return options;
        }
        catch { throw new InvalidOperationException("Google client import rejected; use the downloaded Desktop app client JSON and a valid sender address."); }
    }

    public async Task<FoundationGmailDeliveryOptions> AuthorizeAsync(string clientJson, string sender, CancellationToken cancellationToken)
    {
        var options = ParseDesktopClient(clientJson, sender);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            using var flow = new PkceGoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
            {
                ClientSecrets = new ClientSecrets { ClientId = options.ClientId, ClientSecret = options.ClientSecret },
                Scopes = [GmailService.Scope.GmailSend],
                LoginHint = sender, Prompt = "consent", HttpClientFactory = httpClientFactory,
                DataStore = null // No unprotected SDK disk cache; caller commits only to its protected host store.
            });
            var receiver = codeReceiver ?? new LocalServerCodeReceiver(
                "<html><body>Google authorization returned. You can close this tab and return to Portal setup.</body></html>",
                LocalServerCodeReceiver.CallbackUriChooserStrategy.ForceLoopbackIp);
            var credential = await new AuthorizationCodeInstalledApp(flow, receiver).AuthorizeAsync(sender, deadline.Token);
            var scope = credential.Token.Scope?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (string.IsNullOrWhiteSpace(credential.Token.RefreshToken) || !scope.Contains(GmailService.Scope.GmailSend, StringComparer.Ordinal))
                throw new InvalidOperationException();
            options.RefreshToken = credential.Token.RefreshToken;
            return options;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch
        {
            throw new InvalidOperationException("Google authorization was not completed with retained send permission. No configuration was saved.");
        }
    }
}
