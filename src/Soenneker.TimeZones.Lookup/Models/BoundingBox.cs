using System;

namespace Soenneker.TimeZones.Lookup.Models;

internal readonly record struct BoundingBox(double MinLat, double MaxLat, double MinLon, double MaxLon)
{
    internal static BoundingBox Empty => new(double.MaxValue, double.MinValue, double.MaxValue, double.MinValue);

    internal BoundingBox Include(BoundingBox other) => new(Math.Min(MinLat, other.MinLat), Math.Max(MaxLat, other.MaxLat),
        Math.Min(MinLon, other.MinLon), Math.Max(MaxLon, other.MaxLon));

    public bool Contains(double latitude, double longitude)
    {
        return latitude >= MinLat &&
               latitude <= MaxLat &&
               longitude >= MinLon &&
               longitude <= MaxLon;
    }
}
