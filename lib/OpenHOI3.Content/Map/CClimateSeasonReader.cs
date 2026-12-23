using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenHOI3.Content.Clausewitz;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Weather;

namespace OpenHOI3.Content.Map;

/// <summary>
/// Reads <c>map/openhoi_climates.txt</c>, an enhanced game's climates: a block for each, under a name of the mod's, the
/// palette index of <c>climate.bmp</c> it is painted with and the day's mean temperature of its warmest and its coldest
/// time of the year, in degrees.
///
///     subarctic = { index = 22 summer = 14.5 winter = -18.0 }
///
/// The original never opens the file. A province painted with an index the file names is pulled toward that climate
/// along the year's curve, in place of the original's base, terrain and season (<c>docs/mechanics/weather.md</c>,
/// section 1a); an index it does not name keeps the original's rule. Anything else in the file is reported and passed
/// over: a key that is not one of the three, an index outside 0 to 255 or given twice, a figure that is not a number.
/// </summary>
public static class CClimateSeasonReader
{
	public const string FileName = "map/openhoi_climates.txt";

	private const string IndexKey = "index";
	private const string SummerKey = "summer";
	private const string WinterKey = "winter";

	/// <summary>The climates by palette index, 256 places; empty where the mod gives no file.</summary>
	public static IReadOnlyList<CClimateSeason?> Read(CDirectorySettings directories, Action<string>? warn = null)
	{
		warn ??= CDiagnostics.Problem;
		string path = directories.Resolve(FileName);
		if (!File.Exists(path))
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
		return Read(root, warn, path);
	}

	/// <summary>The climates of a file already parsed.</summary>
	public static IReadOnlyList<CClimateSeason?> Read(ClausewitzNode root, Action<string> warn, string file = FileName)
	{
		var climates = new CClimateSeason?[256];
		foreach (ClausewitzNode entry in root.Children)
		{
			if (!entry.IsBlock || string.IsNullOrEmpty(entry.Key))
			{
				warn(CDiagnostics.Located(file, entry.Line, $"'{entry.Key ?? entry.Value}' is not a climate: a climate is a block, name = {{ index = .. summer = .. winter = .. }}"));
				continue;
			}
			int index = -1;
			CFixedPoint? summer = null;
			CFixedPoint? winter = null;
			bool bad = false;
			foreach (ClausewitzNode figure in entry.Children)
			{
				string key = figure.Key ?? "";
				if (key.Equals(IndexKey, StringComparison.OrdinalIgnoreCase))
				{
					if (!int.TryParse(figure.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index < 0 || index > 255)
					{
						warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: index '{figure.Value}' is not a palette index, 0 to 255"));
						bad = true;
					}
				}
				else if (key.Equals(SummerKey, StringComparison.OrdinalIgnoreCase) || key.Equals(WinterKey, StringComparison.OrdinalIgnoreCase))
				{
					if (!CFixedPoint.TryParse(figure.Value, out CFixedPoint degrees))
					{
						warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: {key} '{figure.Value}' is not a number of degrees"));
						bad = true;
					}
					else if (key.Equals(SummerKey, StringComparison.OrdinalIgnoreCase))
					{
						summer = degrees;
					}
					else
					{
						winter = degrees;
					}
				}
				else
				{
					warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: '{key}' is not read; a climate has {IndexKey}, {SummerKey} and {WinterKey}"));
				}
			}
			if (bad)
			{
				continue;
			}
			if (index < 0 || summer is null || winter is null)
			{
				warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: a climate needs {IndexKey}, {SummerKey} and {WinterKey}; it is passed over"));
				continue;
			}
			if (climates[index] is { } first)
			{
				warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: index {index} is {first.Name}'s already; the first is kept"));
				continue;
			}
			climates[index] = new CClimateSeason(entry.Key, index, summer.Value, winter.Value);
		}
		return climates;
	}
}
