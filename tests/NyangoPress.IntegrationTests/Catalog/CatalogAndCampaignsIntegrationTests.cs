using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NyangoPress.Infrastructure.Notifications;
using NyangoPress.IntegrationTests.Orders;
using NyangoPress.Shared.Catalog;
using NyangoPress.Shared.Common;
using NyangoPress.Shared.Notifications;
using Xunit;

namespace NyangoPress.IntegrationTests.Catalog;

public sealed class CatalogAndCampaignsIntegrationTests(NyangoPressApiFactory factory)
    : IClassFixture<NyangoPressApiFactory>
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private async Task<HttpClient> AuthorizedAsync(string role)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/demo-login", new DemoLoginRequest(role), JsonOpts);
        login.EnsureSuccessStatusCode();
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOpts);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    [Fact]
    public async Task PublicAndAuthenticatedCatalog_And_GarmentRecognizer_WorkEndToEnd()
    {
        var anon = factory.CreateClient();
        var pub = await anon.GetAsync("/api/public/catalog");
        pub.StatusCode.Should().Be(HttpStatusCode.OK);
        var pubBundle = await pub.Content.ReadFromJsonAsync<CatalogBundleDto>(JsonOpts);
        pubBundle!.Garments.Should().NotBeEmpty();
        pubBundle.Prices.Should().NotBeEmpty();

        var cashier = await AuthorizedAsync(Roles.Cashier);
        var pngHeader = Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var recResp = await cashier.PostAsJsonAsync(
            "/api/catalog/recognize-garment",
            new RecognizeGarmentRequest(pngHeader, "costume-bleu.png", "image/png"),
            JsonOpts);
        recResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var suggestions = await recResp.Content.ReadFromJsonAsync<List<GarmentSuggestionDto>>(JsonOpts);
        suggestions.Should().NotBeNull().And.NotBeEmpty();
        suggestions![0].GarmentCode.Should().Be("SUIT");
    }

    [Fact]
    public async Task Campaigns_Summary_Reminders_And_Send_DispatchNotifications()
    {
        var manager = await AuthorizedAsync(Roles.Manager);

        var summaryResp = await manager.GetAsync("/api/campaigns/summary");
        summaryResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var summary = await summaryResp.Content.ReadFromJsonAsync<CampaignSummaryDto>(JsonOpts);
        summary.Should().NotBeNull();
        summary!.Promotions.Should().NotBeEmpty();
        summary.Audiences.Should().HaveCount(3);

        var saveRemResp = await manager.PutAsJsonAsync(
            "/api/campaigns/reminders",
            new SaveReminderConfigRequest(summary.Reminders.Rules, "08:30", "Bonjour {nom}, ticket {ticket} prêt !"),
            JsonOpts);
        saveRemResp.StatusCode.Should().Be(HttpStatusCode.OK);

        var runRemResp = await manager.PostAsync("/api/campaigns/reminders/run", null);
        runRemResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var runResult = await runRemResp.Content.ReadFromJsonAsync<OutboxRunResultDto>(JsonOpts);
        runResult.Should().NotBeNull();

        var fake = factory.Services.GetRequiredService<FakeNotificationService>();
        var before = fake.Sent.Count;

        var sendResp = await manager.PostAsJsonAsync(
            "/api/campaigns/send",
            new SendCampaignRequest("NYANGO10", "ALL_OPTIN", true, true, true, "Profitez de {reduction} avec {code}", null),
            JsonOpts);
        sendResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var sentResult = await sendResp.Content.ReadFromJsonAsync<SendCampaignResultDto>(JsonOpts);
        sentResult!.RecipientsMatched.Should().BeGreaterThan(0);
        fake.Sent.Count.Should().BeGreaterThan(before);
    }
}
