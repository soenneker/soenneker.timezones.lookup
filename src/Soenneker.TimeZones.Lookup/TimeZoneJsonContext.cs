using System.Text.Json.Serialization;
using Soenneker.TimeZones.Lookup.Models;

namespace Soenneker.TimeZones.Lookup;

[JsonSerializable(typeof(TimeZoneCollection))]
internal sealed partial class TimeZoneJsonContext : JsonSerializerContext;
