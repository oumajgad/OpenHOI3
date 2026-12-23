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
/// palette index of <c>climate.bmp</c> it is painted with and, in degrees, the mean of its day and of its night at the
/// warmest and the coldest time of the year:
///
///     subarctic = { index = 22 summer_day = 17.0 summer_night = 11.5 winter_day = -16.5 winter_night = -19.0 }
///
/// A season may give one figure instead, <c>summer = 14.5</c> or <c>winter = -18.0</c>, the mean of day and night,
/// which the day stands half the original's night fall above and the night as far below: 2 degrees in summer, 5 in
/// winter. The original never opens the file. A province painted with an index the file names is pulled toward that
/// climate along the year's curve, in place of the original's base, terrain and season (<c>docs/mechanics/weather.md</c>,
/// section 1a); an index it does not name keeps the original's rule. Anything else in the file is reported and passed
/// over: a key that is not one of these, an index outside 0 to 255 or given twice, a figure that is not a number, a
/// season given both ways or neither.
/// </summary>
public static class CClimateSeasonReader
{
	public const string FileName = "map/openhoi_climates.txt";

	private const string IndexKey = "index";

	/// <summary>The figures a climate may give, each a season's day, night or both.</summary>
	private static readonly string[] FigureKeys = { "summer", "summer_day", "summer_night", "winter", "winter_day", "winter_night" };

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
			var figures = new Dictionary<string, CFixedPoint>(StringComparer.OrdinalIgnoreCase);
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
				else if (Array.Exists(FigureKeys, name => name.Equals(key, StringComparison.OrdinalIgnoreCase)))
				{
					if (!CFixedPoint.TryParse(figure.Value, out CFixedPoint degrees))
					{
						warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: {key} '{figure.Value}' is not a number of degrees"));
						bad = true;
					}
					else
					{
						figures[key] = degrees;
					}
				}
				else
				{
					warn(CDiagnostics.Located(file, figure.Line, $"{entry.Key}: '{key}' is not read; a climate has {IndexKey} and {string.Join(", ", FigureKeys)}"));
				}
			}
			if (bad)
			{
				continue;
			}
			if (index < 0)
			{
				warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: a climate needs an {IndexKey}; it is passed over"));
				continue;
			}
			if (!Season(entry, "summer", CSeasonCurve.SummerNight, figures, file, warn, out CFixedPoint summerDay, out CFixedPoint summerNight)
				| !Season(entry, "winter", CSeasonCurve.WinterNight, figures, file, warn, out CFixedPoint winterDay, out CFixedPoint winterNight))
			{
				continue;
			}
			if (climates[index] is { } first)
			{
				warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: index {index} is {first.Name}'s already; the first is kept"));
				continue;
			}
			climates[index] = new CClimateSeason(entry.Key, index, summerDay, summerNight, winterDay, winterNight);
		}
		return climates;
	}

	/// <summary>
	/// A season's day and night: its own two figures, or the one mean with half the original's night fall either side of
	/// it; false, said, where it is given both ways, only in part or not at all.
	/// </summary>
	private static bool Season(ClausewitzNode entry, string season, long nightFall, Dictionary<string, CFixedPoint> figures,
		string file, Action<string> warn, out CFixedPoint day, out CFixedPoint night)
	{
		bool mean = figures.TryGetValue(season, out CFixedPoint both);
		bool hasDay = figures.TryGetValue(season + "_day", out day);
		bool hasNight = figures.TryGetValue(season + "_night", out night);
		if (mean && !hasDay && !hasNight)
		{
			day = new CFixedPoint(both.Raw + nightFall / 2);
			night = new CFixedPoint(both.Raw - nightFall / 2);
			return true;
		}
		if (!mean && hasDay && hasNight)
		{
			return true;
		}
		warn(CDiagnostics.Located(file, entry.Line, $"{entry.Key}: a climate gives {season} = .. or both {season}_day and {season}_night; it is passed over"));
		return false;
	}
}
