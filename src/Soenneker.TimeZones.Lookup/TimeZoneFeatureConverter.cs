using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using Soenneker.TimeZones.Lookup.Models;

namespace Soenneker.TimeZones.Lookup;

// The serializer buffers one feature at a time. Read the coordinate arrays directly
// so millions of points never need a corresponding JSON document or object graph.
internal sealed class TimeZoneFeatureConverter : JsonConverter<TimeZoneFeature>
{
    public override TimeZoneFeature? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException();

        scoped Utf8JsonReader idReader = default;
        bool hasId = false;
        BoundingBox? configured = null;
        JsonElement fallback = default;
        Utf8JsonReader deferred = default;
        TimeZoneRing[][] polygons = [];
        BoundingBox bounds = BoundingBox.Empty;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            bool isProperties = reader.ValueTextEquals("properties"u8);
            bool isGeometry = reader.ValueTextEquals("geometry"u8);
            reader.Read();
            if (isProperties)
                hasId = ReadProperties(ref reader, out idReader, out configured, out fallback);
            else if (isGeometry && hasId)
            {
                polygons = ReadGeometry(ref reader, out bounds);
                deferred = default;
            }
            else
            {
                if (isGeometry)
                    deferred = reader;
                Skip(ref reader);
            }
        }

        if (!hasId)
            return null;

        // Decode just the last ID, after duplicate property keys have been resolved.
        string? tzid = fallback.ValueKind == JsonValueKind.Object ? fallback.GetProperty("tzid").GetString() : idReader.GetString();
        if (string.IsNullOrWhiteSpace(tzid))
            return null;

        // GeoJSON object members may appear in any order.
        if (deferred.TokenType != JsonTokenType.None)
            polygons = ReadGeometry(ref deferred, out bounds);

        if (polygons.Length == 0)
            return null;

        if (fallback.ValueKind == JsonValueKind.Object && TryReadBoundingBox(fallback, out BoundingBox box))
            configured = box;
        return new TimeZoneFeature(tzid, polygons, configured ?? bounds);
    }

    private static bool ReadProperties(scoped ref Utf8JsonReader reader, out Utf8JsonReader idReader, out BoundingBox? configured, out JsonElement fallback)
    {
        idReader = default;
        configured = null;
        fallback = default;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            Skip(ref reader);
            return false;
        }

        Utf8JsonReader start = reader;
        Span<double> limits = stackalloc double[4];
        int present = 0;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            bool id = reader.ValueTextEquals("tzid"u8);
            int index = id ? -1 :
                reader.ValueTextEquals("minLat"u8) ? 0 :
                reader.ValueTextEquals("maxLat"u8) ? 1 :
                reader.ValueTextEquals("minLon"u8) ? 2 :
                reader.ValueTextEquals("maxLon"u8) ? 3 : -1;
            reader.Read();
            if (id && reader.TokenType is JsonTokenType.String or JsonTokenType.Null)
                idReader = reader;
            else if (index >= 0 && reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out limits[index]))
                present |= 1 << index;
            else if (id || index >= 0)
            {
                // Preserve last-key wins and deferred validation for malformed or incomplete metadata.
                reader = start;
                fallback = JsonElement.ParseValue(ref reader);
                return fallback.TryGetProperty("tzid", out _);
            }
            else
                Skip(ref reader);
        }

        if (present == 0b1111)
            configured = new BoundingBox(limits[0], limits[1], limits[2], limits[3]);
        return idReader.TokenType != JsonTokenType.None;
    }

    private static TimeZoneRing[][] ReadGeometry(ref Utf8JsonReader reader, out BoundingBox bounds)
    {
        bounds = BoundingBox.Empty;
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            Skip(ref reader);
            return [];
        }

        string? type = null;
        Utf8JsonReader deferred = default;
        TimeZoneRing[][] polygons = [];
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            bool isType = reader.ValueTextEquals("type"u8);
            bool isCoordinates = reader.ValueTextEquals("coordinates"u8);
            reader.Read();
            if (isType)
                type = reader.TokenType != JsonTokenType.String ? reader.GetString() :
                    reader.ValueTextEquals("Polygon"u8) ? "Polygon" :
                    reader.ValueTextEquals("MultiPolygon"u8) ? "MultiPolygon" : null;
            else if (isCoordinates && type is "Polygon" or "MultiPolygon")
            {
                polygons = ReadCoordinates(ref reader, type, ref bounds);
                deferred = default;
            }
            else
            {
                if (isCoordinates)
                    deferred = reader;
                Skip(ref reader);
            }
        }

        if (type is not ("Polygon" or "MultiPolygon"))
            return [];

        return deferred.TokenType == JsonTokenType.None ? polygons : ReadCoordinates(ref deferred, type, ref bounds);
    }

    private static void Skip(ref Utf8JsonReader reader)
    {
        if (!reader.TrySkip())
            throw new JsonException();
    }

    private static TimeZoneRing[][] ReadCoordinates(ref Utf8JsonReader reader, string type, ref BoundingBox bounds)
    {
        Coordinate[] buffer = ArrayPool<Coordinate>.Shared.Rent(256);
        try
        {
            if (type == "Polygon")
                return [ReadPolygon(ref reader, ref buffer, ref bounds)];

            RequireArray(reader);
            if (!reader.Read() || reader.TokenType == JsonTokenType.EndArray)
                return [];
            TimeZoneRing[] first = ReadPolygon(ref reader, ref buffer, ref bounds);
            if (!reader.Read() || reader.TokenType == JsonTokenType.EndArray)
                return [first];

            var polygons = new List<TimeZoneRing[]> { first };
            do
            {
                polygons.Add(ReadPolygon(ref reader, ref buffer, ref bounds));
            } while (reader.Read() && reader.TokenType != JsonTokenType.EndArray);
            return polygons.ToArray();
        }
        finally
        {
            ArrayPool<Coordinate>.Shared.Return(buffer);
        }
    }

    private static TimeZoneRing[] ReadPolygon(ref Utf8JsonReader reader, ref Coordinate[] points, ref BoundingBox bounds)
    {
        RequireArray(reader);
        TimeZoneRing? first = null;
        List<TimeZoneRing>? rings = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            RequireArray(reader);
            int count = 0;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                RequireArray(reader);
                reader.Read();
                if (reader.TokenType == JsonTokenType.EndArray)
                    continue;

                double longitude = reader.GetDouble();
                reader.Read();
                if (reader.TokenType == JsonTokenType.EndArray)
                    continue;

                if (count == points.Length)
                {
                    Coordinate[] larger = ArrayPool<Coordinate>.Shared.Rent(checked(count * 2));
                    points.CopyTo(larger, 0);
                    ArrayPool<Coordinate>.Shared.Return(points);
                    points = larger;
                }

                points[count++] = new Coordinate(longitude, reader.GetDouble());
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    Skip(ref reader);
            }

            if (count != 0)
            {
                var ring = new TimeZoneRing(points.AsSpan(0, count).ToArray());
                bounds = bounds.Include(ring.Bounds);
                if (first is null)
                    first = ring;
                else
                    (rings ??= [first]).Add(ring);
            }
        }

        if (rings is not null)
            return rings.ToArray();

        return first is null ? [] : [first];
    }

    private static void RequireArray(in Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException("Expected a coordinate array.");
    }

    private static bool TryReadBoundingBox(JsonElement propertiesElement, out BoundingBox boundingBox)
    {
        boundingBox = default;

        if (!propertiesElement.TryGetProperty("minLat", out JsonElement minLatElement) ||
            !propertiesElement.TryGetProperty("maxLat", out JsonElement maxLatElement) ||
            !propertiesElement.TryGetProperty("minLon", out JsonElement minLonElement) ||
            !propertiesElement.TryGetProperty("maxLon", out JsonElement maxLonElement))
        {
            return false;
        }

        boundingBox = new BoundingBox(minLatElement.GetDouble(), maxLatElement.GetDouble(), minLonElement.GetDouble(), maxLonElement.GetDouble());
        return true;
    }

    public override void Write(Utf8JsonWriter writer, TimeZoneFeature value, JsonSerializerOptions options) => throw new NotSupportedException();
}
