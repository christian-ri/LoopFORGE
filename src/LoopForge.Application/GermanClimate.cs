using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public enum ClimateLookupError { Access, Unavailable, Rejected, InvalidResponse }

public sealed class ClimateLookupException(ClimateLookupError error) : Exception(error.ToString())
{
    public ClimateLookupError Error { get; } = error;
}

public sealed class GermanClimate(HttpClient client)
{
    public const string Reference = "BWP-Klima-API v1.0 · DIN/TS 12831-1";
    static readonly Uri Endpoint = new("https://api.waermepumpe.de/api/1.0/climate/zip");

    public static bool IsPostalCode(string code) =>
        code.Length == 5 && code.All(c => c is >= '0' and <= '9');

    public async Task<ClimateLocation> LookupAsync(string postalCode, string token, CancellationToken cancellationToken)
    {
        if (!IsPostalCode(postalCode)) throw new ArgumentException("Expected a five-digit German postal code.", nameof(postalCode));
        if (string.IsNullOrWhiteSpace(token) || token.Any(char.IsWhiteSpace)) throw new ClimateLookupException(ClimateLookupError.Access);
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { zipCode = postalCode });
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new ClimateLookupException(ClimateLookupError.Access);
            if (!response.IsSuccessStatusCode)
                throw new ClimateLookupException((int)response.StatusCode >= 429
                    ? ClimateLookupError.Unavailable : ClimateLookupError.Rejected);
            using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var data = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            var root = data.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("zip", out var zip) || zip.ValueKind != JsonValueKind.String ||
                zip.GetString() != postalCode ||
                !root.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String ||
                title.GetString() is not { Length: > 0 and <= 200 } town || string.IsNullOrWhiteSpace(town) ||
                !root.TryGetProperty("designOutsideTemperature", out var value) ||
                value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double outside) ||
                outside is not (>= -60 and <= 80))
                throw new ClimateLookupException(ClimateLookupError.InvalidResponse);

            return new(town.Trim(), postalCode, "Deutschland", Reference, false)
            {
                Bwp = new(postalCode, outside, DateTimeOffset.UtcNow, OptionalNumber(root, "averageAnnualTemperature"),
                    OptionalNumber(root, "altitude"))
            };
        }
        catch (JsonException)
        {
            throw new ClimateLookupException(ClimateLookupError.InvalidResponse);
        }
        catch (Exception e) when (e is HttpRequestException or IOException ||
                                  e is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ClimateLookupException(ClimateLookupError.Unavailable);
        }
    }

    static double? OptionalNumber(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetDouble(out double number) && double.IsFinite(number) ? number : null;
}

