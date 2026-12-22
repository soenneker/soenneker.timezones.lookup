using System;
using System.Collections.Generic;

namespace Soenneker.TimeZones.Lookup.Models;

internal sealed class TimeZoneIndex
{
    private const int _degrees = 5;
    private const int _columns = 360 / _degrees;
    private const int _rows = 180 / _degrees;
    private readonly int[] _offsets = new int[_rows * _columns + 1];
    private readonly (TimeZoneFeature Feature, TimeZoneRing[] Polygon)[] _candidates;

    internal TimeZoneIndex(List<TimeZoneFeature> features)
    {
        // Count into the next slot, then reuse each start position as a write cursor.
        IndexPolygons(features, null);
        int total = 0;
        for (int i = 1; i < _offsets.Length; i++)
        {
            int count = _offsets[i];
            _offsets[i] = total;
            total = checked(total + count);
        }

        // Filling in file order leaves each cursor at the exclusive end of its cell.
        _candidates = new (TimeZoneFeature, TimeZoneRing[])[total];
        IndexPolygons(features, _candidates);
    }

    private void IndexPolygons(List<TimeZoneFeature> features, (TimeZoneFeature, TimeZoneRing[])[]? candidates)
    {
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
                    int end = y * _columns + maxX + 1;
                    for (int slot = y * _columns + minX + 1; slot <= end; slot++)
                    {
                        int position = _offsets[slot]++;
                        if (candidates is not null)
                            candidates[position] = (feature, polygon);
                    }
                }
            }
        }
    }

    private static int Column(double longitude) => (int)Math.Clamp((longitude + 180) / _degrees, 0, _columns - 1);

    private static int Row(double latitude) => (int)Math.Clamp((latitude + 90) / _degrees, 0, _rows - 1);

    internal string? Find(double latitude, double longitude)
    {
        int cell = Row(latitude) * _columns + Column(longitude);
        int end = _offsets[cell + 1];
        for (int i = _offsets[cell]; i < end; i++)
        {
            (TimeZoneFeature feature, TimeZoneRing[] polygon) = _candidates[i];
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
