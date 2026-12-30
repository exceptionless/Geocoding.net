using System.Net;
using System.Net.Http;
using Geocoding.Google;
using Geocoding.Tests.Utility;
using Xunit;

namespace Geocoding.Tests;

[Collection("Settings")]
public class GoogleGeocoderTest : GeocoderTest
{
    public GoogleGeocoderTest(SettingsFixture settings)
        : base(settings) { }

    protected override IGeocoder CreateGeocoder()
    {
        String apiKey = _settings.GoogleApiKey;
        SettingsFixture.SkipIfMissing(apiKey, nameof(SettingsFixture.GoogleApiKey));
        GoogleTestGuard.EnsureAvailable(apiKey);
        return new GoogleGeocoder(apiKey);
    }

    [Theory]
    [InlineData("United States", GoogleAddressType.Country)]
    [InlineData("Illinois, US", GoogleAddressType.AdministrativeAreaLevel1)]
    [InlineData("New York, New York", GoogleAddressType.Locality)]
    [InlineData("90210, US", GoogleAddressType.PostalCode)]
    [InlineData("1600 pennsylvania ave washington dc", GoogleAddressType.Premise)]
    [InlineData("muswellbrook 2 New South Wales Australia", GoogleAddressType.Locality)]
    public async Task Geocode_AddressInput_ReturnsCorrectAddressType(string address, GoogleAddressType type)
    {
        var geocoder = GetGeocoder<GoogleGeocoder>();

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.Equal(type, addresses[0].Type);
    }

    [Theory]
    [InlineData("United States", GoogleLocationType.Approximate)]
    [InlineData("Illinois, US", GoogleLocationType.Approximate)]
    [InlineData("Ingalls Corners Road, Canastota, NY 13032, USA", GoogleLocationType.GeometricCenter)]
    [InlineData("51 Harry S. Truman Parkway, Annapolis, MD 21401, USA", GoogleLocationType.RangeInterpolated)]
    [InlineData("1600 pennsylvania ave washington dc", GoogleLocationType.Rooftop)]
    [InlineData("muswellbrook 2 New South Wales Australia", GoogleLocationType.Approximate)]
    public async Task Geocode_AddressInput_ReturnsCorrectLocationType(string address, GoogleLocationType type)
    {
        var geocoder = GetGeocoder<GoogleGeocoder>();

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.Equal(type, addresses[0].LocationType);
    }

    [Theory]
    [InlineData("United States", "fr", "États-Unis")]
    [InlineData("Montreal", "en", "Montreal, QC, Canada")]
    [InlineData("Montreal", "fr", "Montréal, QC, Canada")]
    [InlineData("Montreal", "de", "Montreal, Québec, Kanada")]
    public async Task Geocode_WithLanguage_ReturnsLocalizedAddress(string address, string language, string result)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.Language = language;

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.StartsWith(result, addresses[0].FormattedAddress);
    }

    [Theory]
    [InlineData("Toledo", "us", "Toledo, OH, USA", null)]
    [InlineData("Toledo", "es", "Toledo, Spain", "Toledo, Toledo, Spain")]
    public async Task Geocode_WithRegionBias_ReturnsBiasedResult(string address, string regionBias, string result1, string? result2)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.RegionBias = regionBias;

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        String[] expectedAddresses = String.IsNullOrEmpty(result2) ? new[] { result1 } : new[] { result1, result2 };
        Assert.Contains(addresses[0].FormattedAddress, expectedAddresses);
    }

    [Theory]
    [InlineData("Winnetka", 46, -90, 47, -91, "Winnetka, IL")]
    [InlineData("Winnetka", 34.172684, -118.604794, 34.236144, -118.500938, "Winnetka, Los Angeles, CA, USA")]
    public async Task Geocode_WithBoundsBias_ReturnsBiasedResult(string address, double biasLatitude1, double biasLongitude1, double biasLatitude2, double biasLongitude2, string expectedSubstring)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.BoundsBias = new Bounds(biasLatitude1, biasLongitude1, biasLatitude2, biasLongitude2);

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.Contains(expectedSubstring, addresses[0].FormattedAddress);
        Assert.Contains("USA", addresses[0].FormattedAddress, StringComparison.Ordinal);
        Assert.Contains(addresses, x => HasShortName(x, "US"));
    }

    [Theory]
    [InlineData("Wimbledon")]
    [InlineData("Birmingham")]
    [InlineData("Manchester")]
    [InlineData("York")]
    public async Task Geocode_WithGBCountryFilter_ExcludesUSResults(string address)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.ComponentFilters = new List<GoogleComponentFilter>();
        geocoder.ComponentFilters.Add(new GoogleComponentFilter(GoogleComponentFilterType.Country, "GB"));

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.DoesNotContain(addresses, x => HasShortName(x, "US"));
        Assert.Contains(addresses, x => HasShortName(x, "GB"));
    }

    [Theory]
    [InlineData("Wimbledon")]
    [InlineData("Birmingham")]
    [InlineData("Manchester")]
    [InlineData("York")]
    public async Task Geocode_WithUSCountryFilter_ExcludesGBResults(string address)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.ComponentFilters = new List<GoogleComponentFilter>();
        geocoder.ComponentFilters.Add(new GoogleComponentFilter(GoogleComponentFilterType.Country, "US"));

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.Contains(addresses, x => HasShortName(x, "US"));
        Assert.DoesNotContain(addresses, x => HasShortName(x, "GB"));
    }

    [Theory]
    [InlineData("Washington")]
    [InlineData("Franklin")]
    public async Task Geocode_WithAdminAreaFilter_ReturnsFilteredResults(string address)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.ComponentFilters = new List<GoogleComponentFilter>();
        geocoder.ComponentFilters.Add(new GoogleComponentFilter(GoogleComponentFilterType.AdministrativeArea, "KS"));

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.Contains(addresses, x => HasShortName(x, "KS"));
        Assert.DoesNotContain(addresses, x => HasShortName(x, "MA"));
        Assert.DoesNotContain(addresses, x => HasShortName(x, "LA"));
        Assert.DoesNotContain(addresses, x => HasShortName(x, "NJ"));
    }

    [Theory]
    [InlineData("Rothwell")]
    public async Task Geocode_WithPostalCodeFilter_ReturnsExpectedRegionalResults(string address)
    {
        // Arrange
        var geocoder = GetGeocoder<GoogleGeocoder>();
        geocoder.ComponentFilters = new List<GoogleComponentFilter>();
        geocoder.ComponentFilters.Add(new GoogleComponentFilter(GoogleComponentFilterType.PostalCode, "NN14"));

        // Act
        var addresses = (await geocoder.GeocodeAsync(address, TestContext.Current.CancellationToken)).ToArray();

        // Assert
        Assert.Contains(addresses, x => HasShortName(x, "Northamptonshire"));
        Assert.DoesNotContain(addresses, x => HasShortName(x, "West Yorkshire"));
        Assert.DoesNotContain(addresses, x => HasShortName(x, "Moreton Bay"));
    }

    [Fact]
    public async Task Geocode_HttpFailure_PreservesInnerExceptionPreview()
    {
        // Arrange
        var body = new string('x', 300);
        var geocoder = new TestableGoogleGeocoder(new TestHttpMessageHandler((_, _) => TestHttpMessageHandler.CreateResponseAsync(HttpStatusCode.BadRequest, "Bad Request", body)));

        // Act
        var exception = await Assert.ThrowsAsync<GoogleGeocodingException>(() => geocoder.GeocodeAsync("1600 pennsylvania ave nw, washington dc", TestContext.Current.CancellationToken));

        // Assert
        Assert.NotNull(exception.InnerException);
        Assert.Contains("Google request failed (400 Bad Request).", exception.InnerException!.Message, StringComparison.Ordinal);
        Assert.Contains("Response preview:", exception.InnerException.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(body, exception.InnerException.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Geocode_TransportFailure_WrapsInnerException()
    {
        // Arrange
        var geocoder = new TestableGoogleGeocoder(new TestHttpMessageHandler((_, _) => throw new HttpRequestException("socket failure")));

        // Act
        var exception = await Assert.ThrowsAsync<GoogleGeocodingException>(() => geocoder.GeocodeAsync("1600 pennsylvania ave nw, washington dc", TestContext.Current.CancellationToken));

        // Assert
        Assert.IsType<HttpRequestException>(exception.InnerException);
        Assert.Contains("socket failure", exception.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Geocode_WithSuppliedHttpClient_ReusesClientWithoutDisposingIt()
    {
        // Arrange
        var requests = new List<Uri?>();
        using var client = CreateZeroResultsClient(requests);
        var geocoder = new GoogleGeocoder("test-key", client);

        // Act
        await geocoder.GeocodeAsync("first", TestContext.Current.CancellationToken);
        await geocoder.ReverseGeocodeAsync(38.8976777, -77.036517, TestContext.Current.CancellationToken);
        using var response = await client.GetAsync("https://example.com/", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, requests.Count);
        Assert.Contains("key=test-key", requests[0]!.Query, StringComparison.Ordinal);
        Assert.Contains("latlng=", requests[1]!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Geocode_WithBusinessKeyAndSuppliedHttpClient_SendsSignedRequest()
    {
        // Arrange
        var requests = new List<Uri?>();
        using var client = CreateZeroResultsClient(requests);
        var geocoder = new GoogleGeocoder(new BusinessKey("client-id", "vNIXE0xscrmjlyV-12Nj_BvUPaw="), client);

        // Act
        await geocoder.GeocodeAsync("first", TestContext.Current.CancellationToken);

        // Assert
        var request = Assert.Single(requests);
        Assert.Contains("client=client-id", request!.Query, StringComparison.Ordinal);
        Assert.Contains("signature=", request.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Geocode_WithoutSuppliedHttpClient_DisposesBuiltClient()
    {
        // Arrange
        var geocoder = new TestableGoogleGeocoder(new TestHttpMessageHandler((_, _) => TestHttpMessageHandler.CreateResponseAsync(HttpStatusCode.OK, body: ZeroResultsBody)));

        // Act
        await geocoder.GeocodeAsync("first", TestContext.Current.CancellationToken);

        // Assert
        await Assert.ThrowsAsync<ObjectDisposedException>(() => geocoder.LastBuiltClient!.GetAsync("https://example.com/", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Constructor_NullHttpClient_ThrowsArgumentNullException()
    {
        // Act & Assert
        Assert.Equal("httpClient", Assert.Throws<ArgumentNullException>(() => new GoogleGeocoder("test-key", null!)).ParamName);
        Assert.Equal("httpClient", Assert.Throws<ArgumentNullException>(() => new GoogleGeocoder(new BusinessKey("client-id", "vNIXE0xscrmjlyV-12Nj_BvUPaw="), null!)).ParamName);
    }

    [Fact]
    public void Proxy_WithSuppliedHttpClient_ThrowsInvalidOperationException()
    {
        // Arrange
        using var client = new HttpClient();
        var geocoder = new GoogleGeocoder("test-key", client);

        // Act & Assert
        Assert.Throws<InvalidOperationException>(() => geocoder.Proxy = new WebProxy("http://localhost:8888"));
        Assert.Null(geocoder.Proxy);
    }

    private const string ZeroResultsBody = "<GeocodeResponse><status>ZERO_RESULTS</status></GeocodeResponse>";

    private static HttpClient CreateZeroResultsClient(ICollection<Uri?> requests)
    {
        return new HttpClient(new TestHttpMessageHandler((request, _) =>
        {
            requests.Add(request.RequestUri);
            return TestHttpMessageHandler.CreateResponseAsync(HttpStatusCode.OK, body: ZeroResultsBody);
        }));
    }

    private static bool HasShortName(GoogleAddress address, string shortName)
    {
        return address.Components.Any(component => String.Equals(component.ShortName, shortName, StringComparison.Ordinal));
    }

    private sealed class TestableGoogleGeocoder : GoogleGeocoder
    {
        private readonly HttpMessageHandler _handler;

        public TestableGoogleGeocoder(HttpMessageHandler handler)
        {
            _handler = handler;
        }

        public HttpClient? LastBuiltClient { get; private set; }

        protected override HttpClient BuildClient()
        {
            return LastBuiltClient = new HttpClient(_handler, disposeHandler: false);
        }
    }
}
