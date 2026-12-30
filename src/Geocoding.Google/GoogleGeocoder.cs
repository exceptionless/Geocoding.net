using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Xml.XPath;

namespace Geocoding.Google;

/// <summary>
/// Provides geocoding and reverse geocoding through the Google Maps geocoding API.
/// </summary>
/// <remarks>
/// https://developers.google.com/maps/documentation/geocoding/overview
/// </remarks>
public class GoogleGeocoder : IGeocoder
{
    private string? _apiKey;
    private BusinessKey? _businessKey;
    private IWebProxy? _proxy;
    private readonly HttpClient? _httpClient;
    private const string KeyMessage = "Only one of BusinessKey or ApiKey should be set on the GoogleGeocoder.";
    private const string ProxyMessage = "Proxy can not be set when an HttpClient is supplied. Configure the proxy on the supplied HttpClient instead.";

    /// <summary>
    /// Initializes a new instance of the <see cref="GoogleGeocoder"/> class.
    /// </summary>
    public GoogleGeocoder()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GoogleGeocoder"/> class.
    /// </summary>
    /// <param name="businessKey">The Google business key used to sign requests.</param>
    public GoogleGeocoder(BusinessKey businessKey)
    {
        BusinessKey = businessKey;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GoogleGeocoder"/> class.
    /// </summary>
    /// <param name="apiKey">The Google Maps API key.</param>
    public GoogleGeocoder(string apiKey)
    {
        ApiKey = apiKey;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GoogleGeocoder"/> class that sends requests with the supplied HTTP client.
    /// </summary>
    /// <param name="businessKey">The Google business key used to sign requests.</param>
    /// <param name="httpClient">The HTTP client used for every request. The caller owns it; the geocoder never disposes it.</param>
    public GoogleGeocoder(BusinessKey businessKey, HttpClient httpClient)
        : this(businessKey)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="GoogleGeocoder"/> class that sends requests with the supplied HTTP client.
    /// </summary>
    /// <param name="apiKey">The Google Maps API key.</param>
    /// <param name="httpClient">The HTTP client used for every request. The caller owns it; the geocoder never disposes it.</param>
    public GoogleGeocoder(string apiKey, HttpClient httpClient)
        : this(apiKey)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    /// <summary>
    /// Gets or sets the Google Maps API key.
    /// </summary>
    public string? ApiKey
    {
        get { return _apiKey; }
        set
        {
            if (_businessKey is not null)
                throw new InvalidOperationException(KeyMessage);
            if (String.IsNullOrWhiteSpace(value))
                throw new ArgumentException("ApiKey can not be null or empty.", nameof(ApiKey));

            _apiKey = value;
        }
    }

    /// <summary>
    /// Gets or sets the Google business key used to sign requests.
    /// </summary>
    public BusinessKey? BusinessKey
    {
        get { return _businessKey; }
        set
        {
            if (!String.IsNullOrEmpty(_apiKey))
                throw new InvalidOperationException(KeyMessage);
            if (value is null)
                throw new ArgumentNullException(nameof(BusinessKey));

            _businessKey = value;
        }
    }

    /// <summary>
    /// Gets or sets the proxy used for Google requests.
    /// </summary>
    /// <exception cref="InvalidOperationException">An HTTP client was supplied. Configure the proxy on that client instead.</exception>
    public IWebProxy? Proxy
    {
        get { return _proxy; }
        set
        {
            if (value is not null && _httpClient is not null)
                throw new InvalidOperationException(ProxyMessage);

            _proxy = value;
        }
    }

    /// <summary>
    /// Gets or sets the language used for results.
    /// </summary>
    public string? Language { get; set; }
    /// <summary>
    /// Gets or sets the regional bias used for requests.
    /// </summary>
    public string? RegionBias { get; set; }
    /// <summary>
    /// Gets or sets the bounds bias used for requests.
    /// </summary>
    public Bounds? BoundsBias { get; set; }
    /// <summary>
    /// Gets or sets the Google component filters used for requests.
    /// </summary>
    public IList<GoogleComponentFilter>? ComponentFilters { get; set; }

    /// <summary>
    /// Gets the base Google service URL including configured request options.
    /// </summary>
    public string ServiceUrl
    {
        get
        {
            var builder = new StringBuilder();
            builder.Append("https://maps.googleapis.com/maps/api/geocode/xml?{0}={1}");

            if (!String.IsNullOrEmpty(Language))
            {
                builder.Append("&language=");
                builder.Append(WebUtility.UrlEncode(Language));
            }

            if (!String.IsNullOrEmpty(RegionBias))
            {
                builder.Append("&region=");
                builder.Append(WebUtility.UrlEncode(RegionBias));
            }

            if (!String.IsNullOrEmpty(ApiKey))
            {
                builder.Append("&key=");
                builder.Append(WebUtility.UrlEncode(ApiKey));
            }

            if (BusinessKey is not null)
            {
                builder.Append("&client=");
                builder.Append(WebUtility.UrlEncode(BusinessKey.ClientId));
                if (BusinessKey.HasChannel)
                {
                    builder.Append("&channel=");
                    builder.Append(WebUtility.UrlEncode(BusinessKey.Channel));
                }
            }

            if (BoundsBias is not null)
            {
                builder.Append("&bounds=");
                builder.Append(BoundsBias.SouthWest.Latitude.ToString(CultureInfo.InvariantCulture));
                builder.Append(",");
                builder.Append(BoundsBias.SouthWest.Longitude.ToString(CultureInfo.InvariantCulture));
                builder.Append("|");
                builder.Append(BoundsBias.NorthEast.Latitude.ToString(CultureInfo.InvariantCulture));
                builder.Append(",");
                builder.Append(BoundsBias.NorthEast.Longitude.ToString(CultureInfo.InvariantCulture));
            }

            if (ComponentFilters is not null)
            {
                builder.Append("&components=");
                builder.Append(String.Join("|", ComponentFilters.Select(x => x.ComponentFilter)));
            }

            return builder.ToString();
        }
    }

    /// <inheritdoc />
    public Task<IEnumerable<GoogleAddress>> GeocodeAsync(string address, CancellationToken cancellationToken = default(CancellationToken))
    {
        if (String.IsNullOrEmpty(address))
            throw new ArgumentNullException(nameof(address));

        var request = BuildWebRequest("address", WebUtility.UrlEncode(address));
        return ProcessRequest(request, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IEnumerable<GoogleAddress>> ReverseGeocodeAsync(Location location, CancellationToken cancellationToken = default(CancellationToken))
    {
        if (location is null)
            throw new ArgumentNullException(nameof(location));

        return ReverseGeocodeAsync(location.Latitude, location.Longitude, cancellationToken);
    }

    /// <inheritdoc />
    public Task<IEnumerable<GoogleAddress>> ReverseGeocodeAsync(double latitude, double longitude, CancellationToken cancellationToken = default(CancellationToken))
    {
        var request = BuildWebRequest("latlng", BuildGeolocation(latitude, longitude));
        return ProcessRequest(request, cancellationToken);
    }

    private string BuildAddress(string street, string city, string state, string postalCode, string country)
    {
        return $"{street} {city}, {state} {postalCode}, {country}";
    }

    private string BuildGeolocation(double latitude, double longitude)
    {
        return String.Format(CultureInfo.InvariantCulture, "{0:0.00000000},{1:0.00000000}", latitude, longitude);
    }

    private async Task<IEnumerable<GoogleAddress>> ProcessRequest(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            using var ownedClient = _httpClient is null ? BuildClient() : null;
            var client = _httpClient ?? ownedClient!;
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var preview = await BuildResponsePreviewAsync(response.Content).ConfigureAwait(false);
                throw new GoogleGeocodingException(new HttpRequestException($"Google request failed ({(int)response.StatusCode} {response.ReasonPhrase}).{preview}"));
            }

            return await ProcessWebResponse(response).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not GoogleGeocodingException)
        {
            throw new GoogleGeocodingException(ex);
        }
    }

    /// <summary>
    /// Builds the HTTP client used for a single Google request, which is disposed when the request completes.
    /// Not called when an HTTP client was supplied to the constructor.
    /// </summary>
    /// <returns>The configured HTTP client.</returns>
    protected virtual HttpClient BuildClient()
    {
        if (Proxy is null)
            return new HttpClient();

        var handler = new HttpClientHandler();
        handler.Proxy = Proxy;
        return new HttpClient(handler);
    }

    async Task<IEnumerable<Address>> IGeocoder.GeocodeAsync(string address, CancellationToken cancellationToken)
    {
        return await GeocodeAsync(address, cancellationToken).ConfigureAwait(false);
    }

    async Task<IEnumerable<Address>> IGeocoder.GeocodeAsync(string street, string city, string state, string postalCode, string country, CancellationToken cancellationToken)
    {
        return await GeocodeAsync(BuildAddress(street, city, state, postalCode, country), cancellationToken).ConfigureAwait(false);
    }

    async Task<IEnumerable<Address>> IGeocoder.ReverseGeocodeAsync(Location location, CancellationToken cancellationToken)
    {
        return await ReverseGeocodeAsync(location, cancellationToken).ConfigureAwait(false);
    }

    async Task<IEnumerable<Address>> IGeocoder.ReverseGeocodeAsync(double latitude, double longitude, CancellationToken cancellationToken)
    {
        return await ReverseGeocodeAsync(latitude, longitude, cancellationToken).ConfigureAwait(false);
    }

    private HttpRequestMessage BuildWebRequest(string type, string value)
    {
        string url = String.Format(ServiceUrl, type, value);

        if (BusinessKey is not null)
            url = BusinessKey.GenerateSignature(url);

        return new HttpRequestMessage(HttpMethod.Get, url);
    }

    private static async Task<string> BuildResponsePreviewAsync(HttpContent content)
    {
        using var stream = await content.ReadAsStreamAsync().ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: false);

        char[] buffer = new char[256];
        int read = await reader.ReadBlockAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
        if (read == 0)
            return String.Empty;

        var preview = new string(buffer, 0, read).Trim();
        if (String.IsNullOrWhiteSpace(preview))
            return String.Empty;

        return " Response preview: " + preview + (reader.EndOfStream ? String.Empty : "...");
    }

    private async Task<IEnumerable<GoogleAddress>> ProcessWebResponse(HttpResponseMessage response)
    {
        XPathDocument xmlDoc = await LoadXmlResponse(response).ConfigureAwait(false);
        XPathNavigator nav = xmlDoc.CreateNavigator();

        GoogleStatus status = EvaluateStatus((string)nav.Evaluate("string(/GeocodeResponse/status)"));
        string providerMessage = (string)nav.Evaluate("string(/GeocodeResponse/error_message)");

        if (status != GoogleStatus.Ok && status != GoogleStatus.ZeroResults)
            throw new GoogleGeocodingException(status, String.IsNullOrWhiteSpace(providerMessage) ? null : providerMessage);

        if (status == GoogleStatus.Ok)
            return ParseAddresses(nav.Select("/GeocodeResponse/result")).ToArray();

        return new GoogleAddress[0];
    }

    private async Task<XPathDocument> LoadXmlResponse(HttpResponseMessage response)
    {
        using (Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
        {
            XPathDocument doc = new XPathDocument(stream);
            return doc;
        }
    }

    private IEnumerable<GoogleAddress> ParseAddresses(XPathNodeIterator nodes)
    {
        while (nodes.MoveNext())
        {
            XPathNavigator nav = nodes.Current!;

            GoogleAddressType type = EvaluateType((string)nav.Evaluate("string(type)"));
            string placeId = (string)nav.Evaluate("string(place_id)");
            string formattedAddress = (string)nav.Evaluate("string(formatted_address)");

            var components = ParseComponents(nav.Select("address_component")).ToArray();

            double latitude = (double)nav.Evaluate("number(geometry/location/lat)");
            double longitude = (double)nav.Evaluate("number(geometry/location/lng)");
            Location coordinates = new Location(latitude, longitude);

            double neLatitude = (double)nav.Evaluate("number(geometry/viewport/northeast/lat)");
            double neLongitude = (double)nav.Evaluate("number(geometry/viewport/northeast/lng)");
            Location neCoordinates = new Location(neLatitude, neLongitude);

            double swLatitude = (double)nav.Evaluate("number(geometry/viewport/southwest/lat)");
            double swLongitude = (double)nav.Evaluate("number(geometry/viewport/southwest/lng)");
            Location swCoordinates = new Location(swLatitude, swLongitude);

            var viewport = new GoogleViewport { Northeast = neCoordinates, Southwest = swCoordinates };

            GoogleLocationType locationType = EvaluateLocationType((string)nav.Evaluate("string(geometry/location_type)"));

            Bounds? bounds = null;
            if (nav.SelectSingleNode("geometry/bounds") is not null)
            {
                double neBoundsLatitude = (double)nav.Evaluate("number(geometry/bounds/northeast/lat)");
                double neBoundsLongitude = (double)nav.Evaluate("number(geometry/bounds/northeast/lng)");
                Location neBoundsCoordinates = new Location(neBoundsLatitude, neBoundsLongitude);

                double swBoundsLatitude = (double)nav.Evaluate("number(geometry/bounds/southwest/lat)");
                double swBoundsLongitude = (double)nav.Evaluate("number(geometry/bounds/southwest/lng)");
                Location swBoundsCoordinates = new Location(swBoundsLatitude, swBoundsLongitude);

                bounds = new Bounds(swBoundsCoordinates, neBoundsCoordinates);
            }

            bool isPartialMatch;
            bool.TryParse((string)nav.Evaluate("string(partial_match)"), out isPartialMatch);

            yield return new GoogleAddress(type, formattedAddress, components, coordinates, viewport, bounds, isPartialMatch, locationType, placeId);
        }
    }

    private IEnumerable<GoogleAddressComponent> ParseComponents(XPathNodeIterator nodes)
    {
        while (nodes.MoveNext())
        {
            XPathNavigator nav = nodes.Current!;

            string longName = (string)nav.Evaluate("string(long_name)");
            string shortName = (string)nav.Evaluate("string(short_name)");
            var types = ParseComponentTypes(nav.Select("type")).ToArray();

            if (types.Any()) //don't return an address component with no type
                yield return new GoogleAddressComponent(types, longName, shortName);
        }
    }

    private IEnumerable<GoogleAddressType> ParseComponentTypes(XPathNodeIterator nodes)
    {
        while (nodes.MoveNext())
            yield return EvaluateType(nodes.Current!.InnerXml);
    }

    /// <remarks>
    /// https://developers.google.com/maps/documentation/geocoding/requests-geocoding#StatusCodes
    /// </remarks>
    private GoogleStatus EvaluateStatus(string status)
    {
        switch (status)
        {
            case "OK": return GoogleStatus.Ok;
            case "ZERO_RESULTS": return GoogleStatus.ZeroResults;
            case "OVER_QUERY_LIMIT": return GoogleStatus.OverQueryLimit;
            case "REQUEST_DENIED": return GoogleStatus.RequestDenied;
            case "INVALID_REQUEST": return GoogleStatus.InvalidRequest;
            case "OVER_DAILY_LIMIT": return GoogleStatus.OverDailyLimit;
            case "UNKNOWN_ERROR": return GoogleStatus.UnknownError;
            default: return GoogleStatus.Error;
        }
    }

    /// <remarks>
    /// https://developers.google.com/maps/documentation/geocoding/requests-geocoding#Types
    /// </remarks>
    private GoogleAddressType EvaluateType(string type)
    {
        switch (type)
        {
            case "street_address": return GoogleAddressType.StreetAddress;
            case "route": return GoogleAddressType.Route;
            case "intersection": return GoogleAddressType.Intersection;
            case "political": return GoogleAddressType.Political;
            case "country": return GoogleAddressType.Country;
            case "administrative_area_level_1": return GoogleAddressType.AdministrativeAreaLevel1;
            case "administrative_area_level_2": return GoogleAddressType.AdministrativeAreaLevel2;
            case "administrative_area_level_3": return GoogleAddressType.AdministrativeAreaLevel3;
            case "administrative_area_level_4": return GoogleAddressType.AdministrativeAreaLevel4;
            case "administrative_area_level_5": return GoogleAddressType.AdministrativeAreaLevel5;
            case "administrative_area_level_6": return GoogleAddressType.AdministrativeAreaLevel6;
            case "administrative_area_level_7": return GoogleAddressType.AdministrativeAreaLevel7;
            case "colloquial_area": return GoogleAddressType.ColloquialArea;
            case "locality": return GoogleAddressType.Locality;
            case "sublocality": return GoogleAddressType.SubLocality;
            case "neighborhood": return GoogleAddressType.Neighborhood;
            case "premise": return GoogleAddressType.Premise;
            case "subpremise": return GoogleAddressType.Subpremise;
            case "postal_code": return GoogleAddressType.PostalCode;
            case "natural_feature": return GoogleAddressType.NaturalFeature;
            case "airport": return GoogleAddressType.Airport;
            case "park": return GoogleAddressType.Park;
            case "point_of_interest": return GoogleAddressType.PointOfInterest;
            case "post_box": return GoogleAddressType.PostBox;
            case "street_number": return GoogleAddressType.StreetNumber;
            case "floor": return GoogleAddressType.Floor;
            case "room": return GoogleAddressType.Room;
            case "postal_town": return GoogleAddressType.PostalTown;
            case "establishment": return GoogleAddressType.Establishment;
            case "sublocality_level_1": return GoogleAddressType.SubLocalityLevel1;
            case "sublocality_level_2": return GoogleAddressType.SubLocalityLevel2;
            case "sublocality_level_3": return GoogleAddressType.SubLocalityLevel3;
            case "sublocality_level_4": return GoogleAddressType.SubLocalityLevel4;
            case "sublocality_level_5": return GoogleAddressType.SubLocalityLevel5;
            case "postal_code_suffix": return GoogleAddressType.PostalCodeSuffix;
            case "postal_code_prefix": return GoogleAddressType.PostalCodePrefix;
            case "plus_code": return GoogleAddressType.PlusCode;
            case "landmark": return GoogleAddressType.Landmark;
            case "parking": return GoogleAddressType.Parking;
            case "bus_station": return GoogleAddressType.BusStation;
            case "train_station": return GoogleAddressType.TrainStation;
            case "transit_station": return GoogleAddressType.TransitStation;

            default: return GoogleAddressType.Unknown;
        }
    }

    /// <remarks>
    /// https://developers.google.com/maps/documentation/geocoding/?csw=1#Results
    /// </remarks>
    private GoogleLocationType EvaluateLocationType(string type)
    {
        switch (type)
        {
            case "ROOFTOP": return GoogleLocationType.Rooftop;
            case "RANGE_INTERPOLATED": return GoogleLocationType.RangeInterpolated;
            case "GEOMETRIC_CENTER": return GoogleLocationType.GeometricCenter;
            case "APPROXIMATE": return GoogleLocationType.Approximate;

            default: return GoogleLocationType.Unknown;
        }
    }
}
