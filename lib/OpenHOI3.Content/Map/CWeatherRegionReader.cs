using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenHOI3.Content.Clausewitz;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Weather;

namespace OpenHOI3.Content.Map;

/// <summary>
/// Reads <c>map/openhoi_weather_regions.txt</c>, an enhanced game's weather regions: a block for each, under a name of
/// the mod's, the provinces it holds and the weather figures they take in the place of their climate's - any a climate
/// gives, each for the year or by <c>summer_</c> and <c>winter_</c>:
///
///     russia_plain = { provinces = { 241 242 245 } summer_humidity = 0.3 winter_humidity = 1 winter_precipitation = 10 summer_precipitation = 0 }
///
/// A province keeps its climate's temperatures and whatever figure the region does not give. So the climates of
/// <c>map/openhoi_climates.txt</c>, which <c>climate.bmp</c>'s 256 palette places bound, group the map by its
/// temperatures, and the regions by its rain, without a place of the palette each. The original never opens the file
/// (<c>docs/mechanics/weather.md</c>, section 1a). Anything else is reported and passed over: a key that is not one of
/// these, a province that is not on the map, has no climate of the file's or is in a region already.
/// </summary>
public static class CWeatherRegionReader
{
	public const string FileName = "map/openhoi_weather_regions.txt";

	private const string ProvincesKey = "provinces";

	/// <summary>
	/// Each province's climate with its region's figures in the place of its own, by province id - null for a province
	/// in no region; empty where the mod gives no file.
	/// </summary>
	public static IReadOnlyList<CClimateSeason?> Read(CDirectorySettings directories, IReadOnlyList<CClimateSeason?> climates,
		IReadOnlyList<int> climateIndices, Action<string>? warn = null)
	{
		warn ??= CDiagnostics.Problem;
		string path = directories.Resolve(FileName);
		if (!File.Exists(path) || climates.Count == 0)
		{
			return Array.Empty<CClimateSeason?>();
		}
		ClausewitzNode root;
		try
		{
			root = ClausewitzParser.ParseFile(path);
		}
		catch (Exception e)
		{
			warn(CDiagnostics.Located(path, 0, $"could not be read: {e.Message}"));
			return Array.Empty<CClimateSeason?>();
		}
		return Read(root, climates, climateIndices, warn, path);
	}

	/// <summary>The regions of a file already parsed, laid over the climates of the provinces by their palette indices.</summary>
	public static IReadOnlyList<CClimateSeason?> Read(ClausewitzNode root, IReadOnlyList<CClimateSeason?> climates,
		IReadOnlyList<int> climateIndices, Action<string> warn, string file = FileName)
	{
		var regional = new CClimateSeason?[climateIndices.Count];
		var regionOf = new string?[climateIndices.Count];
		foreach (ClausewitzNode entry in root.Children)
		{
			if (!entry.IsBlock || string.IsNullOrEmpty(entry.Key))
			{
				warn(CDiagnostics.Located(file, entry.Line, $"'{entry.Key ?? entry.Value}' is not a weather region: a region is a block, name = {{ provinces = {{ .. }} humidity = .. }}"));
				continue;
			}
			var members = new List<int>();
			var figures = new Dictionary<string, CFixedPoint>(StringComparer.OrdinalIgnoreCase);
			foreach (ClausewitzNode figure in entry.Children)
			{
				string key = figure.Key ?? "";
				if (key.Equals(ProvincesKey, StringComparison.OrdinalIgnoreCase) && figure.IsBlock)
				{
					foreach (ClausewitzNode member in figure.Children)
					{
						string text = member.Key ?? member.Value ?? "";
						if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id))
						{
							members.Add(id);
						}
						else
						{
							warn(CDiagnostics.Located(file, member.Line, $"{entry.Key}: '{text}' is not a province's number"));
						}
					}
				}
				else if (CClimateSeasonReader.IsWeatherKey(key))
				{
					if (CFixedPoint.TryParse(figure.Value, out CFixedPoint amount))
					{
						figures[key] = amount;
					}
					else
					{
						warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: {key} '{figure.Value}' is not a number; it is left out"));
					}
				}
				else
				{
					warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: '{key}' is not read; a weather region has {ProvincesKey} = {{ .. }} and, "
						+ "for the year or by summer_ and winter_, humidity, precipitation, wind, sea_wind, sea_precipitation and front_wind"));
				}
			}
			CClimateFigure? humidity = CClimateSeasonReader.Weather(entry, "humidity", figures, file, warn);
			CClimateFigure? precipitation = CClimateSeasonReader.Weather(entry, "precipitation", figures, file, warn);
			CClimateFigure? wind = CClimateSeasonReader.Weather(entry, "wind", figures, file, warn);
			CClimateFigure? seaWind = CClimateSeasonReader.Weather(entry, "sea_wind", figures, file, warn);
			CClimateFigure? seaPrecipitation = CClimateSeasonReader.Weather(entry, "sea_precipitation", figures, file, warn);
			CClimateFigure? frontWind = CClimateSeasonReader.Weather(entry, "front_wind", figures, file, warn);
			foreach (int id in members)
			{
				if (id <= 0 || id >= climateIndices.Count)
				{
					warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: province {id} is not on the map"));
					continue;
				}
				int index = climateIndices[id];
				if (index < 0 || index >= climates.Count || climates[index] is not { } climate)
				{
					warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: province {id} has no climate of {CClimateSeasonReader.FileName}; it keeps the original's weather"));
					continue;
				}
				if (regionOf[id] is { } first)
				{
					warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: province {id} is in {first} already; the first is kept"));
					continue;
				}
				regionOf[id] = entry.Key;
				regional[id] = climate with
				{
					Humidity = humidity ?? climate.Humidity,
					Precipitation = precipitation ?? climate.Precipitation,
					Wind = wind ?? climate.Wind,
					SeaWind = seaWind ?? climate.SeaWind,
					SeaPrecipitation = seaPrecipitation ?? climate.SeaPrecipitation,
					FrontWind = frontWind ?? climate.FrontWind,
				};
			}
		}
		return regional;
	}
}
