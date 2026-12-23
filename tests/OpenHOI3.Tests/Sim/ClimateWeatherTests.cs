using System;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Provinces;
using OpenHOI3.Sim.Rules;
using OpenHOI3.Sim.Weather;

namespace OpenHOI3.Tests.Sim;

/// <summary>
/// An enhanced game's climate weather, against <c>docs/mechanics/weather.md</c>, section 1a: a climate's own
/// <c>humidity</c>, <c>precipitation</c> and <c>wind</c> in place of the terrain's and the calm, and the define
/// <c>OPENHOI_LAND_RAIN_BAR</c>, on a map 1000 high on 15 July, the warmest of the year.
/// </summary>
public class ClimateWeatherTests
{
	private static readonly CTerrain Plains = new("plains", false, CColor.Gray);

	private static readonly CTerrain Ocean = new("ocean", true, CColor.Gray);

	private static CClimateSeason Climate(CClimateFigure? humidity = null, CClimateFigure? precipitation = null, CClimateFigure? wind = null,
		CClimateFigure? seaWind = null) =>
		new("temperate", 120, CFixedPoint.FromInt(10), CFixedPoint.FromInt(10), CFixedPoint.FromInt(0), CFixedPoint.FromInt(0),
			humidity, precipitation, wind, seaWind);

	private static CGameState World(CClimateSeason climate, bool enhanced = true)
	{
		var table = new CClimateSeason?[256];
		table[climate.Index] = climate;
		var state = new CGameState(new CDate(1936, 7, 15), new[] { new CProvince(0, "", isSea: false) }, Array.Empty<OpenHOI3.Sim.Countries.CCountry>())
		{
			MapWidth = 1000, MapHeight = 1000, ClimateSeasons = table,
		};
		if (enhanced)
		{
			state.Rules.CopyFrom(new CRules(Array.Empty<EFix>(), Array.Empty<EChoice>()));
		}
		state.Defines.Set(CProvinceWeather.Section, "PRESSUREMIN", CFixedPoint.FromInt(870));
		state.Defines.Set(CProvinceWeather.Section, "PRESSUREMAX", CFixedPoint.FromInt(1090));
		state.Defines.Set(CProvinceWeather.Section, "MAXHUMIDITY", CFixedPoint.FromInt(100));
		return state;
	}

	/// <summary>A province at latitude 700, painted with the climate, at 10 degrees and the default pressure.</summary>
	private static CProvince At(CGameState state, bool sea = false)
	{
		var province = new CProvince(1, "p", isSea: sea)
		{
			CentreY = 850, IsNorthern = true, Terrain = sea ? Ocean : Plains, ClimateIndex = 120,
		};
		province.Weather.Temperature = CFixedPoint.FromInt(10);
		province.Weather.Pressure = CFixedPoint.FromInt(1013);
		province.Climate = CClimate.Of(state, province);
		return province;
	}

	[Fact]
	public void A_climate_s_humidity_takes_the_place_of_the_terrain_s_on_land()
	{
		// Plains have no humidity, so in the original the land gathers none of its own.
		CGameState plain = World(Climate());
		CProvince dry = At(plain);
		CProvinceWeather.Update(plain, dry);
		Assert.Equal(CFixedPoint.Zero, dry.Weather.Humidity);

		// With the climate's summer 0.3: (1000 - 650) x 10 degrees x 0.3 x 5 = 5.25 in the hour, the pressure 1013 standing
		// 650 of the way from 870 to 1090.
		CGameState wet = World(Climate(humidity: new CClimateFigure(300, 1000)));
		CProvince gathers = At(wet);
		CProvinceWeather.Update(wet, gathers);
		Assert.Equal(CFixedPoint.Parse("5.25"), gathers.Weather.Humidity);

		// Outside an enhanced game the file is not read, and the terrain's stays.
		CGameState original = World(Climate(humidity: new CClimateFigure(300, 1000)), enhanced: false);
		CProvince kept = At(original);
		CProvinceWeather.Update(original, kept);
		Assert.Equal(CFixedPoint.Zero, kept.Weather.Humidity);
	}

	[Fact]
	public void A_climate_s_precipitation_lowers_the_bar_for_cloud_on_land_and_not_at_sea()
	{
		// Humidity 10 at 10 degrees is a wetness of 10, under plains' bar of 50 - 0 - 30: the cloud thins by 0.05.
		CClimateSeason readily = Climate(precipitation: new CClimateFigure(15000, 15000));
		CGameState state = World(readily);
		CProvince land = At(state);
		land.Weather.Humidity = CFixedPoint.FromInt(10);
		land.Weather.CloudCoverage = CFixedPoint.Parse("0.1");
		CProvinceWeather.Update(state, land);
		// The climate's 15 brings the bar to 5: the cloud gathers 0.2, and away from a front rains 2 x 0.3 of it at once.
		Assert.Equal(CFixedPoint.Parse("0.6"), land.Weather.Precipitation);

		// The sea keeps its terrain's: 50 is far over its wetness, and the cloud thins.
		CProvince sea = At(state, sea: true);
		sea.Weather.Humidity = CFixedPoint.FromInt(10);
		sea.Weather.CloudCoverage = CFixedPoint.Parse("0.1");
		CProvinceWeather.Update(state, sea);
		Assert.Equal(CFixedPoint.Parse("0.05"), sea.Weather.CloudCoverage);
	}

	[Fact]
	public void Away_from_a_front_the_wind_settles_a_quarter_of_the_way_to_the_climate_s()
	{
		CGameState calm = World(Climate());
		CProvince dying = At(calm);
		dying.Weather.WindSpeed = CFixedPoint.FromInt(20);
		CProvinceWeather.Update(calm, dying);
		Assert.Equal(CFixedPoint.FromInt(15), dying.Weather.WindSpeed);

		CGameState windy = World(Climate(wind: new CClimateFigure(12000, 30000)));
		CProvince settling = At(windy);
		settling.Weather.WindSpeed = CFixedPoint.FromInt(20);
		CProvinceWeather.Update(windy, settling);
		Assert.Equal(CFixedPoint.FromInt(18), settling.Weather.WindSpeed);
		settling.Weather.WindSpeed = CFixedPoint.Zero;
		CProvinceWeather.Update(windy, settling);
		Assert.Equal(CFixedPoint.FromInt(3), settling.Weather.WindSpeed);

		// A sea zone settles to the climate's sea_wind where it gives one, and to its wind where it does not.
		CGameState coast = World(Climate(wind: new CClimateFigure(12000, 12000), seaWind: new CClimateFigure(28000, 28000)));
		CProvince offshore = At(coast, sea: true);
		CProvinceWeather.Update(coast, offshore);
		Assert.Equal(CFixedPoint.FromInt(7), offshore.Weather.WindSpeed);
		CProvince ashore = At(coast);
		CProvinceWeather.Update(coast, ashore);
		Assert.Equal(CFixedPoint.FromInt(3), ashore.Weather.WindSpeed);
		CProvince plainSea = At(windy, sea: true);
		CProvinceWeather.Update(windy, plainSea);
		Assert.Equal(CFixedPoint.FromInt(3), plainSea.Weather.WindSpeed);
	}

	[Fact]
	public void A_winter_s_wind_chill_counts_only_the_wind_above_the_climate_s_own()
	{
		// 15 January, frozen ground, a day's target of -10: the original's chill is 0.125 x wind + 5.
		CClimateSeason cold = new("cold", 120, CFixedPoint.FromInt(10), CFixedPoint.FromInt(10), CFixedPoint.FromInt(-10),
			CFixedPoint.FromInt(-10), Wind: new CClimateFigure(8000, 12000));
		var table = new CClimateSeason?[256];
		table[120] = cold;
		var state = new CGameState(new CDate(1937, 1, 15), new[] { new CProvince(0, "", isSea: false) }, Array.Empty<OpenHOI3.Sim.Countries.CCountry>())
		{
			MapWidth = 1000, MapHeight = 1000, ClimateSeasons = table,
		};
		state.Rules.CopyFrom(new CRules(Array.Empty<EFix>(), Array.Empty<EChoice>()));
		var province = new CProvince(1, "p", isSea: false) { CentreY = 850, IsNorthern = true, Terrain = Plains, ClimateIndex = 120 };
		province.Weather.Frozen = CFixedPoint.One;
		province.Climate = CClimate.Of(state, province);
		Assert.Equal(5, province.Climate);

		// At the climate's own 12, only the 5.
		province.Weather.WindSpeed = CFixedPoint.FromInt(12);
		Assert.Equal(-15000, CProvinceWeather.BaseTemperature(state, province));
		// At 28, the 16 above it: 2 more.
		province.Weather.WindSpeed = CFixedPoint.FromInt(28);
		Assert.Equal(-17000, CProvinceWeather.BaseTemperature(state, province));
		// Below it, no less than the 5.
		province.Weather.WindSpeed = CFixedPoint.FromInt(4);
		Assert.Equal(-15000, CProvinceWeather.BaseTemperature(state, province));
	}

	[Fact]
	public void The_land_rain_bar_lets_cloud_stand_away_from_a_front_in_an_enhanced_game()
	{
		// No humidity, so the cloud thins from 0.5 to 0.45; at the original's bar of nought all of it rains, 0.9.
		CGameState state = World(Climate());
		CProvince land = At(state);
		land.Weather.CloudCoverage = CFixedPoint.Parse("0.5");
		CProvinceWeather.Update(state, land);
		Assert.Equal(CFixedPoint.Parse("0.9"), land.Weather.Precipitation);

		state.Defines.Set(CProvinceWeather.Section, CProvinceWeather.LandRainBar, CFixedPoint.Parse("0.4"));
		land.Weather.CloudCoverage = CFixedPoint.Parse("0.5");
		CProvinceWeather.Update(state, land);
		Assert.Equal(CFixedPoint.Parse("0.1"), land.Weather.Precipitation);

		// The define is the enhanced mode's: a faithful game rains as the original does.
		CGameState original = World(Climate(), enhanced: false);
		original.Defines.Set(CProvinceWeather.Section, CProvinceWeather.LandRainBar, CFixedPoint.Parse("0.4"));
		CProvince faithful = At(original);
		faithful.Weather.CloudCoverage = CFixedPoint.Parse("0.5");
		CProvinceWeather.Update(original, faithful);
		Assert.Equal(CFixedPoint.Parse("0.9"), faithful.Weather.Precipitation);
	}
}
