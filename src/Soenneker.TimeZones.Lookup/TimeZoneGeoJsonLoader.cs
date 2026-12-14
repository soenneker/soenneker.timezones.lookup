using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Soenneker.TimeZones.Lookup.Models;
using Soenneker.Utils.File.Abstract;
using Soenneker.Utils.Paths.Resources.Abstract;

namespace Soenneker.TimeZones.Lookup;

/// <summary>
/// Represents the time zone geo json loader.
/// </summary>
public sealed class TimeZoneGeoJsonLoader
{
    private static readonly string[] ResourceFileNames = ["timezones.geojson", Path.Combine("Data", "timezones.geojson")];

    private readonly IFileUtil _fileUtil;
    private readonly IResourcesPathUtil _resourcesPathUtil;

    public TimeZoneGeoJsonLoader(IFileUtil fileUtil, IResourcesPathUtil resourcesPathUtil)
    {
        _fileUtil = fileUtil;
        _resourcesPathUtil = resourcesPathUtil;
    }

    internal async ValueTask<TimeZoneIndex> Load(Func<CancellationToken, ValueTask<Stream>>? streamFactory, CancellationToken cancellationToken)
    {
        await using Stream stream = streamFactory is not null
            ? await streamFactory(cancellationToken)
            : await OpenDefaultStream(cancellationToken);

        TimeZoneCollection? collection = await JsonSerializer.DeserializeAsync(stream, TimeZoneJsonContext.Default.TimeZoneCollection, cancellationToken);
        if (collection?.Type != "FeatureCollection")
            throw new InvalidDataException("The timezone GeoJSON must be a FeatureCollection.");

        List<TimeZoneFeature> features = collection.Features ?? throw new InvalidDataException("The timezone GeoJSON is missing a features array.");
        features.RemoveAll(static feature => feature is null);
        return new TimeZoneIndex(features);
    }

    private async ValueTask<Stream> OpenDefaultStream(CancellationToken cancellationToken)
    {
        foreach (string fileName in ResourceFileNames)
        {
            string filePath = await _resourcesPathUtil.GetResourceFilePath(fileName, cancellationToken);

            if (await _fileUtil.Exists(filePath, cancellationToken))
                return _fileUtil.OpenRead(filePath, log: false);
        }

        string expectedPath = await _resourcesPathUtil.GetResourceFilePath(ResourceFileNames[0], cancellationToken);
        throw new FileNotFoundException("Could not find timezone GeoJSON. Expected Soenneker.TimeZones.Data to provide timezones.geojson in Resources.",
            expectedPath);
    }
}
