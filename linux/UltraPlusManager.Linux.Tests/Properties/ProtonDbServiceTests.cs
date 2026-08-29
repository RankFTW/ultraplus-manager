using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UltraPlusManager.Linux.Services;
using Xunit;

namespace UltraPlusManager.Linux.Tests.Properties;

/// <summary>
/// Covers ProtonDbService: parsing the ProtonDB summary API response, caching by
/// AppID, and failure handling. The response shape here matches a real call made
/// against https://www.protondb.com/api/v1/reports/summaries/2358720.json during
/// development (Black Myth: Wukong).
/// </summary>
public class ProtonDbServiceTests
{
    private const string RealisticSummaryJson = """
        {
          "bestReportedTier": "platinum",
          "confidence": "strong",
          "score": 0.81,
          "tier": "gold",
          "total": 203,
          "trendingTier": "gold"
        }
        """;

    [Fact]
    public async Task GetTierAsync_RealisticResponse_ReturnsTier()
    {
        var httpClient = new HttpClient(new MockHttpMessageHandler(RealisticSummaryJson));
        var service = new ProtonDbService(httpClient);

        var tier = await service.GetTierAsync("2358720");

        Assert.Equal("gold", tier);
    }

    [Fact]
    public async Task GetTierAsync_EmptyAppId_ReturnsNull()
    {
        var httpClient = new HttpClient(new MockHttpMessageHandler(RealisticSummaryJson));
        var service = new ProtonDbService(httpClient);

        var tier = await service.GetTierAsync("");

        Assert.Null(tier);
    }

    [Fact]
    public async Task GetTierAsync_NotFoundResponse_ReturnsNullWithoutThrowing()
    {
        var httpClient = new HttpClient(new MockHttpMessageHandler("Not Found", HttpStatusCode.NotFound));
        var service = new ProtonDbService(httpClient);

        var tier = await service.GetTierAsync("999999999");

        Assert.Null(tier);
    }

    [Fact]
    public async Task GetTierAsync_MalformedJson_ReturnsNullWithoutThrowing()
    {
        var httpClient = new HttpClient(new MockHttpMessageHandler("not json"));
        var service = new ProtonDbService(httpClient);

        var tier = await service.GetTierAsync("123");

        Assert.Null(tier);
    }

    [Fact]
    public async Task GetTierAsync_SecondCallForSameAppId_UsesCacheNotSecondRequest()
    {
        var handler = new CountingMockHttpMessageHandler(RealisticSummaryJson);
        var httpClient = new HttpClient(handler);
        var service = new ProtonDbService(httpClient);

        var first = await service.GetTierAsync("2358720");
        var second = await service.GetTierAsync("2358720");

        Assert.Equal("gold", first);
        Assert.Equal("gold", second);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public void GetProtonDbUrl_ReturnsExpectedPageUrl()
    {
        var httpClient = new HttpClient(new MockHttpMessageHandler(RealisticSummaryJson));
        var service = new ProtonDbService(httpClient);

        var url = service.GetProtonDbUrl("2358720");

        Assert.Equal("https://www.protondb.com/app/2358720", url);
    }

    private class MockHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseContent;
        private readonly HttpStatusCode _statusCode;

        public MockHttpMessageHandler(string responseContent, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            _responseContent = responseContent;
            _statusCode = statusCode;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_responseContent)
            };
            return Task.FromResult(response);
        }
    }

    private class CountingMockHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseContent;
        public int CallCount { get; private set; }

        public CountingMockHttpMessageHandler(string responseContent)
        {
            _responseContent = responseContent;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(_responseContent)
            };
            return Task.FromResult(response);
        }
    }
}
