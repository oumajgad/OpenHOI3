using System;
using System.Collections.Generic;
using OpenHOI3.Sim.Provinces;

namespace OpenHOI3.Sim.Weather;

/// <summary>
/// An enhanced game's blend of its climates' temperatures across their borders: each province of the mod's climates is
/// given the average of the four temperatures of every such province within <c>OPENHOI_CLIMATE_BLEND</c> pixels of
/// its centre, its own among them, each weighed by the square of that reach less the square of its distance - so that
/// two climates meet in a slope rather than a step. Made once at load from the map and the climates, never kept in a
/// save (<c>docs/mechanics/weather.md</c>, section 1a).
/// </summary>
public static class CClimateBlend
{
	/// <summary>The reach, in pixels of the map; nought, or no define, keeps each province to its own climate's.</summary>
	public const string Define = "OPENHOI_CLIMATE_BLEND";

	private const int Cell = 64;

	public static void Apply(CGameState state)
	{
		if (!state.Rules.Enhanced || state.ClimateSeasons.Count == 0)
		{
			return;
		}
		long reach = state.Defines[CProvinceWeather.Section, Define].Raw / CFixedPoint.Scale;
		var painted = new List<(CProvince Province, CClimateSeason Climate)>();
		foreach (CProvince province in state.Provinces)
		{
			province.ClimateTemperatures = null;
			if (province.Id > 0 && CProvinceWeather.ClimateOf(state, province) is { } climate)
			{
				painted.Add((province, climate));
			}
		}
		if (reach <= 0 || painted.Count == 0)
		{
			return;
		}

		// The provinces by cells of the map, so that each looks only at those near it.
		int width = Math.Max(state.MapWidth, 1);
		int span = (int)Math.Min(reach, width / 2);
		int columns = (width + Cell - 1) / Cell;
		var cells = new Dictionary<(int, int), List<int>>();
		for (int i = 0; i < painted.Count; i++)
		{
			CProvince p = painted[i].Province;
			(int, int) key = (Mod(p.CentreX, width) / Cell, p.CentreY / Cell);
			if (!cells.TryGetValue(key, out List<int>? list))
			{
				cells[key] = list = new List<int>();
			}
			list.Add(i);
		}
		int reachCells = (span + Cell - 1) / Cell;
		long reachSquared = (long)span * span;
		foreach ((CProvince province, _) in painted)
		{
			long weights = 0, summerDay = 0, summerNight = 0, winterDay = 0, winterNight = 0;
			int cx = Mod(province.CentreX, width) / Cell, cy = province.CentreY / Cell;
			// Across the map's edge the map goes on from the other side; where the reach spans every column, each is
			// looked at once.
			bool everyColumn = 2 * reachCells + 1 >= columns;
			for (int dy = -reachCells; dy <= reachCells; dy++)
			{
				for (int dx = everyColumn ? 0 : -reachCells; dx <= (everyColumn ? columns - 1 : reachCells); dx++)
				{
					if (!cells.TryGetValue((everyColumn ? dx : Mod(cx + dx, columns), cy + dy), out List<int>? list))
					{
						continue;
					}
					foreach (int j in list)
					{
						(CProvince other, CClimateSeason climate) = painted[j];
						long x = Math.Abs(Mod(other.CentreX, width) - Mod(province.CentreX, width));
						x = Math.Min(x, width - x);
						long y = other.CentreY - province.CentreY;
						long weight = reachSquared - (x * x + y * y);
						if (weight <= 0)
						{
							continue;
						}
						weights += weight;
						summerDay += weight * climate.SummerDay.Raw;
						summerNight += weight * climate.SummerNight.Raw;
						winterDay += weight * climate.WinterDay.Raw;
						winterNight += weight * climate.WinterNight.Raw;
					}
				}
			}
			province.ClimateTemperatures = new CClimateTemperatures(
				Divide(summerDay, weights), Divide(summerNight, weights), Divide(winterDay, weights), Divide(winterNight, weights));
		}
	}

	/// <summary>The temperatures a province of the mod's climates is pulled toward: its blend, or its own climate's.</summary>
	public static CClimateTemperatures Of(CProvince province, CClimateSeason climate) =>
		province.ClimateTemperatures ?? new CClimateTemperatures(climate.SummerDay.Raw, climate.SummerNight.Raw,
			climate.WinterDay.Raw, climate.WinterNight.Raw);

	private static int Mod(int value, int by) => ((value % by) + by) % by;

	/// <summary>Rounded half away from nought, so that a blend of equal figures is that figure.</summary>
	private static long Divide(long sum, long weights) =>
		sum >= 0 ? (sum + weights / 2) / weights : -((-sum + weights / 2) / weights);
}
