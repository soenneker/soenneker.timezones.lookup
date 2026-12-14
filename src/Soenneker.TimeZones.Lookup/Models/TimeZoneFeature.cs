using System.Text.Json.Serialization;

namespace Soenneker.TimeZones.Lookup.Models;

[JsonConverter(typeof(TimeZoneFeatureConverter))]
internal sealed record TimeZoneFeature(string Tzid, TimeZoneRing[][] MultiPolygon, BoundingBox BoundingBox);
