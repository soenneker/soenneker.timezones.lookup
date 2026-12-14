using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Soenneker.TimeZones.Lookup.Abstract;
using Soenneker.TimeZones.Lookup.Models;
using Soenneker.Utils.AsyncSingleton;

namespace Soenneker.TimeZones.Lookup;

/// <inheritdoc cref="ITimeZoneLookupUtil"/>
public sealed class TimeZoneLookupUtil : ITimeZoneLookupUtil
{
    private readonly AsyncSingleton<TimeZoneIndex> _index;

    public TimeZoneLookupUtil(TimeZoneGeoJsonLoader geoJsonLoader)
    {
        _index = new AsyncSingleton<TimeZoneIndex>(cancellationToken => geoJsonLoader.Load(null, cancellationToken));
    }

    public TimeZoneLookupUtil(TimeZoneGeoJsonLoader geoJsonLoader, Func<CancellationToken, ValueTask<Stream>> streamFactory)
    {
        _index = new AsyncSingleton<TimeZoneIndex>(cancellationToken => geoJsonLoader.Load(streamFactory, cancellationToken));
    }

    public async ValueTask<string?> GetTimeZoneId(double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        ValidateCoordinate(latitude, longitude);

        TimeZoneIndex index = await _index.Get(cancellationToken);
        return index.Find(latitude, longitude);
    }

    private static void ValidateCoordinate(double latitude, double longitude)
    {
        if (double.IsNaN(latitude) || latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude), latitude, "Latitude must be between -90 and 90.");

        if (double.IsNaN(longitude) || longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude), longitude, "Longitude must be between -180 and 180.");
    }
}
