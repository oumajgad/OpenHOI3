using System;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Provinces;
using OpenHOI3.Sim.Rules;
using OpenHOI3.Sim.Weather;

namespace OpenHOI3.Tests.Sim;

/// <summary>
/// An enhanced game's year as a curve, against <c>docs/mechanics/weather.md</c>, section 1a: the curve itself, the
/// climates of <c>map/openhoi_climates.txt</c> and the choice <c>smooth_seasons</c>, on a map 1000 high.
/// </summary>
public class SeasonCurveTests
{
	private static readonly CTerrain Mountain = new("mountain", false, CColor.Gray) { Temperature = CFixedPoint.FromInt(-10) };

	private static CGameState World(CDate date, CRules? rules, params CClimateSeason[] climates)
	{
		var table = new CClimateSeason?[256];
		foreach (CClimateSeason climate in climates)
		{
			table[climate.Index] = climate;
		}
		var state = new CGameState(date, new[] { new CProvince(0, "", isSea: false) }, Array.Empty<OpenHOI3.Sim.Countries.CCountry>())
		{
			MapWidth = 1000, MapHeight = 1000, ClimateSeasons = table,
		};
		if (rules is not null)
		{
			state.Rules.CopyFrom(rules);
		}
		return state;
	}

	private static CRules Enhanced(params EChoice[] choices) => new(Array.Empty<EFix>(), choices);

	/// <summary>A province at a latitude, thousandths of the way from the map's middle to its top; negative for the south.</summary>
	private static CProvince At(int latitude, int climateIndex = 120, string baseTemperature = "3")
	{
		return new CProvince(1, "p", isSea: false)
		{
			CentreY = 500 + latitude / 2, IsNorthern = latitude >= 0, Terrain = Mountain, ClimateIndex = climateIndex,
			BaseTemperature = CFixedPoint.Parse(baseTemperature),
		};
	}

	private static long Target(CGameState state, CProvince province, bool night = false)
	{
		province.Climate = CClimate.Of(state, province);
		province.IsNight = night;
		return CProvinceWeather.BaseTemperature(state, province);
	}

	private static readonly CClimateSeason Moscow = new("continental", 120, CFixedPoint.Parse("19.5"), CFixedPoint.Parse("-9.5"));

	[Fact]
	public void The_curve_is_coldest_on_15_January_warmest_on_15_July_and_eased_at_both_ends()
	{
		Assert.Equal(1000, CSeasonCurve.Cold(new CDate(1936, 1, 15).DayNumber % CDate.DaysPerYear));
		Assert.Equal(0, CSeasonCurve.Cold(new CDate(1936, 7, 15).DayNumber % CDate.DaysPerYear));
		long last = 1001;
		for (int day = CSeasonCurve.Coldest; day <= CSeasonCurve.Warmest; day++)
		{
			long cold = CSeasonCurve.Cold(day);
			Assert.True(cold <= last, $"day {day} is colder than the day before");
			last = cold;
		}
		for (int day = CSeasonCurve.Warmest; day < CSeasonCurve.Coldest + CDate.DaysPerYear; day++)
		{
			long cold = CSeasonCurve.Cold(day);
			Assert.True(cold >= last, $"day {day} is warmer than the day before");
			last = cold;
		}
		// Eased: a day next to the coldest has barely moved, a day in the middle of the warming moves the most.
		Assert.True(1000 - CSeasonCurve.Cold(CSeasonCurve.Coldest + 1) < 2);
		int middle = CSeasonCurve.Coldest + (CSeasonCurve.Warmest - CSeasonCurve.Coldest) / 2;
		Assert.True(CSeasonCurve.Cold(middle) - CSeasonCurve.Cold(middle + 1) >= 6);
		// No day is more than about a tenth of a degree's worth of the swing from the day before, for a swing of 30 degrees.
		for (int day = 0; day < CDate.DaysPerYear; day++)
		{
			Assert.True(Math.Abs(CSeasonCurve.Cold(day + 1) - CSeasonCurve.Cold(day)) <= 9);
		}
		Assert.Equal(500, CSeasonCurve.Smooth(500));
	}

	[Fact]
	public void A_climate_of_the_file_is_its_summer_in_July_and_its_winter_in_January_with_the_night_either_side()
	{
		CProvince province = At(700);
		CGameState july = World(new CDate(1936, 7, 15), Enhanced(), Moscow);
		CGameState january = World(new CDate(1937, 1, 15), Enhanced(), Moscow);

		// The day stands half the night's fall above the day's mean, the night as far below: 2 degrees in summer, 5 in winter.
		Assert.Equal(20500, Target(july, province));
		Assert.Equal(18500, Target(july, province, night: true));
		Assert.Equal(-7000, Target(january, province));
		Assert.Equal(-12000, Target(january, province, night: true));
		// The terrain's temperature and the original's base play no part: the climate is the place's own.
		Assert.Equal(-10000, Mountain.Temperature.Raw);

		// In between, between: mid-April lies between the two, and turns no step from one day to the next.
		long april = Target(World(new CDate(1936, 4, 15), Enhanced(), Moscow), province);
		Assert.InRange(april, -7000, 20500);
		long next = Target(World(new CDate(1936, 4, 16), Enhanced(), Moscow), province);
		Assert.InRange(next - april, 0, 300);
	}

	[Fact]
	public void A_climate_rides_the_curve_where_the_original_has_no_season_and_the_south_takes_its_year_s_middle()
	{
		var tropics = new CClimateSeason("subtropical", 200, CFixedPoint.Parse("28"), CFixedPoint.Parse("12"));
		CProvince cairo = At(100, climateIndex: 200);
		Assert.Equal(29000, Target(World(new CDate(1936, 7, 15), Enhanced(), tropics), cairo));
		Assert.Equal(14500, Target(World(new CDate(1936, 1, 15), Enhanced(), tropics), cairo));

		// The south has no season in the original, so a climate there is the middle of its year all year round ...
		CProvince sydney = At(-500, climateIndex: 200);
		long middle = 20000 + CSeasonCurve.NightFall(500) / 2;
		Assert.Equal(middle, Target(World(new CDate(1936, 7, 15), Enhanced(), tropics), sydney));
		Assert.Equal(middle, Target(World(new CDate(1936, 1, 15), Enhanced(), tropics), sydney));
		// ... and half a year on under southern_seasons.
		Assert.Equal(29000, Target(World(new CDate(1936, 1, 15), Enhanced(EChoice.SouthernSeasons), tropics), sydney));
		Assert.Equal(14500, Target(World(new CDate(1936, 7, 15), Enhanced(EChoice.SouthernSeasons), tropics), sydney));
	}

	[Fact]
	public void An_index_the_file_does_not_name_and_a_faithful_game_keep_the_original_s_steps()
	{
		CProvince unnamed = At(700, climateIndex: 99);
		CProvince named = At(700);
		CGameState july = World(new CDate(1936, 7, 15), Enhanced(), Moscow);
		Assert.Equal(3000 + 5000, Target(july, unnamed));

		// A faithful game reads no climate: its base and its season's step, whatever the table holds.
		CGameState faithful = World(new CDate(1936, 7, 15), null, Moscow);
		Assert.Equal(3000 + 5000, Target(faithful, named));
		Assert.Equal(3000 - 4000 - 4000 - 5000, Target(World(new CDate(1937, 1, 15), null, Moscow), named, night: true));
	}

	[Fact]
	public void Smooth_seasons_draws_the_original_s_base_from_its_summer_to_its_winter_along_the_curve()
	{
		CProvince north = At(700);                    // over 650: the winter's term is -8
		CProvince far = At(960);                      // over 950 too: -10
		CProvince tropics = At(200);                  // 250 or less: no season in the original, and none here
		CRules smooth = Enhanced(EChoice.SmoothSeasons);
		CGameState july = World(new CDate(1936, 7, 15), smooth);
		CGameState january = World(new CDate(1937, 1, 15), smooth);

		Assert.Equal(3000 + 5000, Target(july, north));
		Assert.Equal(3000 + 5000 - 2000, Target(july, north, night: true));
		Assert.Equal(3000 - 8000, Target(january, north));
		Assert.Equal(3000 - 8000 - 5000, Target(january, north, night: true));
		Assert.Equal(3000 - 10000, Target(january, far));
		Assert.Equal(3000 + 5000, Target(january, tropics));
		Assert.Equal(3000 + 5000 - 2000, Target(january, tropics, night: true));

		// The original's step from late autumn's +1 to winter's -8 is gone: no day differs from the next by a step.
		long previous = Target(World(new CDate(1936, 10, 1), smooth), north);
		for (var date = new CDate(1936, 10, 2); date.DayNumber <= new CDate(1937, 1, 15).DayNumber; date = date.AddDays(1))
		{
			long now = Target(World(date, smooth), north);
			Assert.InRange(previous - now, 0, 150);
			previous = now;
		}

		// Without the choice an enhanced game keeps the steps.
		Assert.Equal(3000 + 1000, Target(World(new CDate(1936, 10, 1), Enhanced()), north));
	}
}
