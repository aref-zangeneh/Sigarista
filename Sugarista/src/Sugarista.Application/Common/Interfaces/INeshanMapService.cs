using Sugarista.Application.Locations;

namespace Sugarista.Application.Common.Interfaces;

public sealed record NeshanReverseGeocodeDto(
    bool Success,
    string? FormattedAddress,
    string? Neighbourhood,
    string? City,
    string? State,
    string? RouteName,
    int? TehranZone,
    bool? InTrafficZone,
    bool? InOddEvenZone,
    string? Source,
    string? ErrorMessage = null);

public sealed record NeshanSearchItemDto(
    string Title,
    string Address,
    string? Neighbourhood,
    string? Region,
    string? Category,
    double Lat,
    double Lng);

public sealed record NeshanTestResultDto(
    bool Ok,
    bool ServiceKeyConfigured,
    bool WebMapKeyConfigured,
    string Message,
    string? SampleAddress = null,
    int? SampleTehranZone = null);

public interface INeshanMapService
{
    Task<NeshanReverseGeocodeDto> ReverseGeocodeAsync(double lat, double lng, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<NeshanSearchItemDto>> SearchAsync(
        string term,
        double? centerLat = null,
        double? centerLng = null,
        CancellationToken cancellationToken = default);

    Task<DistanceMeasurement> CalculateDistanceAsync(
        double originLat,
        double originLng,
        double destLat,
        double destLng,
        string? vehicleTypeOverride = null,
        string? modeOverride = null,
        CancellationToken cancellationToken = default);

    Task<NeshanTestResultDto> TestConnectionAsync(CancellationToken cancellationToken = default);
}
