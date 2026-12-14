using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Soenneker.TimeZones.Lookup.Models;

internal sealed class TimeZoneCollection
{
    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("features")]
    public List<TimeZoneFeature>? Features { get; set; }
}
