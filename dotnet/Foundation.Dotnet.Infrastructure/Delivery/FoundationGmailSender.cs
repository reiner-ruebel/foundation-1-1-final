using Foundation.Dotnet.Application.Delivery;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Gmail.v1;
using Google.Apis.Services;

namespace Foundation.Dotnet.Infrastructure.Delivery;

public sealed class FoundationGmailSender : IFoundationGmailSender
{
    private readonly Google.Apis.Http.IHttpClientFactory? httpClientFactory;
    public FoundationGmailSender() { }
    internal FoundationGmailSender(Google.Apis.Http.IHttpClientFactory httpClientFactory) => this.httpClientFactory = httpClientFactory;

    public async Task<string> SendAsync(FoundationGmailDeliveryOptions options, string rawMessage, CancellationToken cancellationToken)
    {
        if (FoundationGmailDeliveryService.ValidateOptions(options).Count != 0)
            throw new InvalidOperationException("Gmail delivery configuration is incomplete or invalid.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
        try
        {
            using var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
            {
                ClientSecrets = new ClientSecrets { ClientId = options.ClientId, ClientSecret = options.ClientSecret },
                Scopes = [GmailService.Scope.GmailSend],
                HttpClientFactory = httpClientFactory
                // No disk token cache: the installation's protected configuration owns the refresh token.
            });
            var credential = new UserCredential(flow, options.FromAddress, new TokenResponse { RefreshToken = options.RefreshToken });
            using var gmail = new GmailService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = "Foundation Application Mail",
                DefaultExponentialBackOffPolicy = Google.Apis.Http.ExponentialBackOffPolicy.None,
                HttpClientFactory = httpClientFactory
            });
            // Explicit account identity prevents a different authorized mailbox silently becoming the sender.
            var response = await gmail.Users.Messages.Send(new() { Raw = rawMessage }, options.FromAddress).ExecuteAsync(timeout.Token);
            if (string.IsNullOrWhiteSpace(response?.Id)) throw new InvalidOperationException();
            return response.Id;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch
        {
            // Provider errors may contain account details, message content or token responses. Never chain/log them.
            throw new InvalidOperationException("Gmail delivery failed; check Google authorization and service availability. Receipt is unconfirmed.");
        }
    }
}
