using System;
using System.Collections.Generic;

namespace Soenneker.TimeZones.Lookup.Models;

internal sealed class TimeZoneIndex
{
    private const int _degrees = 5;
    private const int _columns = 360 / _degrees;
    private const int _rows = 180 / _degrees;
    private readonly List<(TimeZoneFeature Feature, TimeZoneRing[] Polygon)>?[] _cells = new List<(TimeZoneFeature, TimeZoneRing[])>?[_rows * _columns];

    internal TimeZoneIndex(List<TimeZoneFeature> features)
    {
        // Keep file order within each cell so overlapping zones retain the same priority.
        foreach (TimeZoneFeature feature in features)
        {
            foreach (TimeZoneRing[] polygon in feature.MultiPolygon)
            {
                if (polygon.Length == 0)
                    continue;

                BoundingBox bounds = polygon[0].Bounds;
                int minX = Column(bounds.MinLon - TimeZoneRing.Tolerance);
                int maxX = Column(bounds.MaxLon + TimeZoneRing.Tolerance);
                int maxY = Row(bounds.MaxLat + TimeZoneRing.Tolerance);
                for (int y = Row(bounds.MinLat - TimeZoneRing.Tolerance); y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                        (_cells[y * _columns + x] ??= []).Add((feature, polygon));
                }
            }
        }
    }

    private static int Column(double longitude) => (int)Math.Clamp((longitude + 180) / _degrees, 0, _columns - 1);

    private static int Row(double latitude) => (int)Math.Clamp((latitude + 90) / _degrees, 0, _rows - 1);

    internal string? Find(double latitude, double longitude)
    {
        var candidates = _cells[Row(latitude) * _columns + Column(longitude)];
        if (candidates is null)
            return null;

        foreach ((TimeZoneFeature feature, TimeZoneRing[] polygon) in candidates)
        {
            if (!feature.BoundingBox.Contains(latitude, longitude) || !polygon[0].Contains(latitude, longitude))
                continue;

            int hole = 1;
            while (hole < polygon.Length && !polygon[hole].Contains(latitude, longitude))
                hole++;

            if (hole == polygon.Length)
                return feature.Tzid;
        }

        return null;
    }
}
