using System;

namespace Soenneker.TimeZones.Lookup.Models;

internal sealed class TimeZoneRing
{
    private const int _blockSize = 32;
    internal const double Tolerance = 1e-12;
    private readonly Coordinate[] _points;
    private readonly BoundingBox[] _blocks;
    private readonly BoundingBox[] _groups;

    internal BoundingBox Bounds { get; }

    internal TimeZoneRing(Coordinate[] points)
    {
        _points = points;
        int blockCount = (points.Length - 1) / _blockSize + 1;
        _blocks = blockCount == 1 ? [] : new BoundingBox[blockCount];
        _groups = _blocks.Length <= _blockSize ? [] : new BoundingBox[(_blocks.Length - 1) / _blockSize + 1];
        BoundingBox bounds = BoundingBox.Empty;
        Coordinate previous = points[^1];
        for (int block = 0; block < blockCount; block++)
        {
            // A block owns each edge ending in it, including the closing edge in block zero.
            var box = new BoundingBox(previous.Latitude, previous.Latitude, previous.Longitude, previous.Longitude);
            int end = Math.Min(points.Length, (block + 1) * _blockSize);
            for (int i = block * _blockSize; i < end; i++)
            {
                previous = points[i];
                box = box.Include(new BoundingBox(previous.Latitude, previous.Latitude, previous.Longitude, previous.Longitude));
            }
            if (blockCount > 1)
                _blocks[block] = box;
            bounds = bounds.Include(box);
            if (_groups.Length != 0)
            {
                int group = block / _blockSize;
                _groups[group] = block % _blockSize == 0 ? box : _groups[group].Include(box);
            }
        }
        Bounds = bounds;
    }

    internal bool Contains(double latitude, double longitude)
    {
        if (latitude < Bounds.MinLat - Tolerance || latitude > Bounds.MaxLat + Tolerance ||
            longitude < Bounds.MinLon - Tolerance || longitude > Bounds.MaxLon + Tolerance)
            return false;

        var inside = false;
        if (_blocks.Length == 0)
            return Scan(0, _points.Length, latitude, longitude, ref inside) || inside;
        for (int block = 0; block < _blocks.Length; block++)
        {
            if (_groups.Length != 0 && block % _blockSize == 0)
            {
                BoundingBox group = _groups[block / _blockSize];
                if (latitude < group.MinLat - Tolerance || latitude > group.MaxLat + Tolerance || longitude > group.MaxLon + Tolerance)
                {
                    block += _blockSize - 1;
                    continue;
                }
            }

            BoundingBox box = _blocks[block];
            // A ray to the east cannot cross a block west of the query, or above/below it.
            if (latitude < box.MinLat - Tolerance || latitude > box.MaxLat + Tolerance || longitude > box.MaxLon + Tolerance)
                continue;

            int start = block * _blockSize;
            int end = Math.Min(_points.Length, start + _blockSize);
            if (Scan(start, end, latitude, longitude, ref inside))
                return true;
        }

        return inside;
    }

    // A boundary hit ends the search. Otherwise carry crossing parity into the next block.
    private bool Scan(int start, int end, double latitude, double longitude, ref bool inside)
    {
        Coordinate previous = _points[start == 0 ? _points.Length - 1 : start - 1];
        for (int i = start; i < end; i++)
        {
            Coordinate current = _points[i];
            // Outside both endpoints by more than the tolerance, neither a crossing nor a boundary hit is possible.
            if ((latitude < previous.Latitude - Tolerance && latitude < current.Latitude - Tolerance) ||
                (latitude > previous.Latitude + Tolerance && latitude > current.Latitude + Tolerance))
            {
                previous = current;
                continue;
            }

            if (IsPointOnSegment(previous, current, latitude, longitude))
                return true;

            if (current.Latitude > latitude != previous.Latitude > latitude &&
                longitude < (previous.Longitude - current.Longitude) * (latitude - current.Latitude) /
                (previous.Latitude - current.Latitude) + current.Longitude)
                inside = !inside;

            previous = current;
        }
        return false;
    }

    private static bool IsPointOnSegment(Coordinate a, Coordinate b, double latitude, double longitude)
    {
        double cross = (longitude - a.Longitude) * (b.Latitude - a.Latitude) - (latitude - a.Latitude) * (b.Longitude - a.Longitude);

        if (Math.Abs(cross) > Tolerance)
            return false;

        return longitude >= Math.Min(a.Longitude, b.Longitude) - Tolerance &&
               longitude <= Math.Max(a.Longitude, b.Longitude) + Tolerance &&
               latitude >= Math.Min(a.Latitude, b.Latitude) - Tolerance &&
               latitude <= Math.Max(a.Latitude, b.Latitude) + Tolerance;
    }
}
