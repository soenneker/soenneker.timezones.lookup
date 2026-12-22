using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Soenneker.TimeZones.Lookup.Abstract;
using Soenneker.Tests.HostedUnit;

namespace Soenneker.TimeZones.Lookup.Tests;

[ClassDataSource<Host>(Shared = SharedType.PerTestSession)]
public sealed class TimeZoneLookupUtilTests : HostedUnitTest
{
    private readonly ITimeZoneLookupUtil _util;
    private readonly TimeZoneGeoJsonLoader _geoJsonLoader;

    public TimeZoneLookupUtilTests(Host host) : base(host)
    {
        _util = Resolve<ITimeZoneLookupUtil>(true);
        _geoJsonLoader = Resolve<TimeZoneGeoJsonLoader>(true);
    }

    [Test]
    public async ValueTask Grid_extremes_preserve_edge_tolerance_and_empty_cells(CancellationToken cancellationToken)
    {
        const string geoJson = """
            {"type":"FeatureCollection","features":[
              {"properties":{"tzid":"South"},"geometry":{"type":"Polygon","coordinates":[[[-180,-90],[-175,-90],[-175,-85],[-180,-85],[-180,-90]]]}},
              {"properties":{"tzid":"North"},"geometry":{"type":"Polygon","coordinates":[[[175,85],[180,85],[180,90],[175,90],[175,85]]]}}
            ]}
            """;
        var util = new TimeZoneLookupUtil(_geoJsonLoader, _ => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(geoJson))));
        (await util.GetTimeZoneId(-90, -180, cancellationToken)).Should().Be("South");
        (await util.GetTimeZoneId(-85, -175, cancellationToken)).Should().Be("South");
        (await util.GetTimeZoneId(0, 0, cancellationToken)).Should().BeNull();
        (await util.GetTimeZoneId(85, 175, cancellationToken)).Should().Be("North");
        (await util.GetTimeZoneId(90, 180, cancellationToken)).Should().Be("North");
    }

    [Test]
    public async ValueTask Last_zone_id_wins_and_incomplete_bounds_use_geometry(CancellationToken cancellationToken)
    {
        const string geoJson = """
            {"type":"FeatureCollection","features":[
              {"geometry":{"type":"Polygon","coordinates":[[[0,0],[2,0],[2,2],[0,2],[0,0]]]},
               "properties":{"tzid":"Old","extra":{"tzid":"Nested"},"minLon":null,"tzid":"New"}}
            ]}
            """;
        var util = new TimeZoneLookupUtil(_geoJsonLoader, _ => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(geoJson))));
        (await util.GetTimeZoneId(1, 1, cancellationToken)).Should().Be("New");
    }

    [Test]
    public void Default()
    {
        _util.Should().NotBeNull();
    }

    [Test]
    public async ValueTask GetTimeZoneId_should_resolve_real_locations_from_packaged_data(CancellationToken cancellationToken)
    {
        string? chicago = await _util.GetTimeZoneId(41.8781, -87.6298, cancellationToken: cancellationToken);
        string? newYork = await _util.GetTimeZoneId(40.7128, -74.0060, cancellationToken: cancellationToken);
        string? losAngeles = await _util.GetTimeZoneId(34.0522, -118.2437, cancellationToken: cancellationToken);
        string? denver = await _util.GetTimeZoneId(39.7392, -104.9903, cancellationToken: cancellationToken);
        string? honolulu = await _util.GetTimeZoneId(21.3069, -157.8583, cancellationToken: cancellationToken);
        string? tokyo = await _util.GetTimeZoneId(35.6762, 139.6503, cancellationToken: cancellationToken);
        string? sydney = await _util.GetTimeZoneId(-33.8688, 151.2093, cancellationToken: cancellationToken);
        string? abidjan = await _util.GetTimeZoneId(5.36, -4.0083, cancellationToken: cancellationToken);

        chicago.Should().Be("America/Chicago");
        newYork.Should().Be("America/New_York");
        losAngeles.Should().Be("America/Los_Angeles");
        denver.Should().Be("America/Denver");
        honolulu.Should().Be("Pacific/Honolulu");
        tokyo.Should().Be("Asia/Tokyo");
        sydney.Should().Be("Australia/Sydney");
        abidjan.Should().Be("Africa/Abidjan");
    }

    [Test]
    public async ValueTask GetTimeZoneId_should_return_matching_tzid(CancellationToken cancellationToken)
    {
        var util = new TimeZoneLookupUtil(_geoJsonLoader, CreateGeoJsonStream);

        string? result = await util.GetTimeZoneId(5, 5, cancellationToken: cancellationToken);

        result.Should().Be("Etc/Test");
    }

    [Test]
    public async ValueTask GetTimeZoneId_should_return_null_when_no_polygon_contains_coordinate(CancellationToken cancellationToken)
    {
        var util = new TimeZoneLookupUtil(_geoJsonLoader, CreateGeoJsonStream);

        string? result = await util.GetTimeZoneId(50, 50, cancellationToken: cancellationToken);

        result.Should().BeNull();
    }

    [Test]
    public async ValueTask GetTimeZoneId_should_exclude_polygon_holes(CancellationToken cancellationToken)
    {
        var util = new TimeZoneLookupUtil(_geoJsonLoader, CreateGeoJsonStream);

        string? result = await util.GetTimeZoneId(14, 14, cancellationToken: cancellationToken);

        result.Should().BeNull();
    }

    [Test]
    public async ValueTask GetTimeZoneId_should_throw_for_invalid_latitude(CancellationToken cancellationToken)
    {
        var util = new TimeZoneLookupUtil(_geoJsonLoader, CreateGeoJsonStream);

        Func<Task> action = async () => await util.GetTimeZoneId(91, 0, cancellationToken: cancellationToken);

        await action.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Test]
    public async ValueTask Reordered_fields_preserve_boundaries_and_feature_priority(CancellationToken cancellationToken)
    {
        const string geoJson = """
            {"features":[
              {"properties":{}},
              {"geometry":{"coordinates":[[[175,85,0],[180,85],[180,90],[175,90]]],"type":"Polygon"},
               "properties":{"tzid":"First"}},
              {"properties":{"tzid":"Second"},"geometry":{"type":"Polygon","coordinates":[[[174,84],[180,84],[180,90],[174,90]]]}}
            ],"type":"FeatureCollection"}
            """;
        var util = new TimeZoneLookupUtil(_geoJsonLoader, _ => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(geoJson))));

        (await util.GetTimeZoneId(90, 180, cancellationToken)).Should().Be("First");
        (await util.GetTimeZoneId(87, 175, cancellationToken)).Should().Be("First");
        (await util.GetTimeZoneId(85, 174, cancellationToken)).Should().Be("Second");
        (await util.GetTimeZoneId(-90, -180, cancellationToken)).Should().BeNull();
    }

    [Test]
    public async ValueTask MultiPolygon_preserves_all_islands_and_skips_empty_features(CancellationToken cancellationToken)
    {
        const string geoJson = """
            {"type":"FeatureCollection","features":[
              {"properties":{"tzid":"Empty"},"geometry":{"type":"MultiPolygon","coordinates":[]}},
              {"properties":{"tzid":"One"},"geometry":{"type":"MultiPolygon","coordinates":[[[[0,0],[2,0],[2,2],[0,2]]]]}},
              {"properties":{"tzid":"Two"},"geometry":{"type":"MultiPolygon","coordinates":[
                [[[5,5],[7,5],[7,7],[5,7]]],[[[10,10],[12,10],[12,12],[10,12]]]]}}
            ]}
            """;
        var util = new TimeZoneLookupUtil(_geoJsonLoader, _ => ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(geoJson))));

        (await util.GetTimeZoneId(1, 1, cancellationToken)).Should().Be("One");
        (await util.GetTimeZoneId(6, 6, cancellationToken)).Should().Be("Two");
        (await util.GetTimeZoneId(11, 11, cancellationToken)).Should().Be("Two");
        (await util.GetTimeZoneId(9, 9, cancellationToken)).Should().BeNull();
    }

    private static ValueTask<Stream> CreateGeoJsonStream(CancellationToken cancellationToken)
    {
        const string geoJson = """
                               {
                                 "type": "FeatureCollection",
                                 "features": [
                                   {
                                     "type": "Feature",
                                     "properties": {
                                       "tzid": "Etc/Test",
                                       "minLat": 0,
                                       "maxLat": 10,
                                       "minLon": 0,
                                       "maxLon": 10
                                     },
                                     "geometry": {
                                       "type": "MultiPolygon",
                                       "coordinates": [[[
                                         [0,0],
                                         [10,0],
                                         [10,10],
                                         [0,10],
                                         [0,0]
                                       ]]]
                                     }
                                   },
                                   {
                                     "type": "Feature",
                                     "properties": {
                                       "tzid": "Etc/Hole",
                                       "minLat": 10,
                                       "maxLat": 20,
                                       "minLon": 10,
                                       "maxLon": 20
                                     },
                                     "geometry": {
                                       "type": "Polygon",
                                       "coordinates": [
                                         [
                                           [10,10],
                                           [20,10],
                                           [20,20],
                                           [10,20],
                                           [10,10]
                                         ],
                                         [
                                           [12,12],
                                           [16,12],
                                           [16,16],
                                           [12,16],
                                           [12,12]
                                         ]
                                       ]
                                     }
                                   }
                                 ]
                               }
                               """;

        Stream stream = new MemoryStream(Encoding.UTF8.GetBytes(geoJson));
        return ValueTask.FromResult(stream);
    }
}
