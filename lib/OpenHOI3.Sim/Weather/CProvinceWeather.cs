using System;
using System.Collections.Generic;
using OpenHOI3.Sim.Provinces;
using OpenHOI3.Sim.Supply;

namespace OpenHOI3.Sim.Weather;

/// <summary>
/// A province's weather made again for the hour, the temperature it is pulled toward, the ranges it is held to and the
/// picture it shows: the original's <c>CWeather::Update</c>, <c>BaseTemperature</c>, <c>Clamp</c> and
/// <c>GraphicName</c>, step for step and in its integer arithmetic. See <c>docs/mechanics/weather.md</c>, section 2.
/// </summary>
public static class CProvinceWeather
{
	public const string Section = CWeatherEffects.WeatherSection;
	public const string PressureMin = "PRESSUREMIN";
	public const string PressureMax = "PRESSUREMAX";
	public const string PressureDefault = "PRESSUREDEFAULT";
	public const string PressureStep = "PRESSURESTEP";
	public const string MaxHumidity = "MAXHUMIDITY";
	public const string MinHumidity = "MINHUMIDITY";
	public const string HourlyFrozenIncrease = "HOURLYFROZENINCREASE";
	public const string HourlyThaw = "HOURLYTHAW";
	public const string TemperatureChangeSpeed = "TEMPERATURECHANGESPEED";
	public const string CloudTemperatureDrop = "CLOUDCOVERAGETEMPERATUREDROP";

	/// <summary>
	/// An enhanced game's: the share of the way to its target a province of the mod's climates goes each hour, in place
	/// of the original's step; nought, the original's step (<c>docs/mechanics/weather.md</c>, section 1a).
	/// </summary>
	public const string ClimateCatchUp = "OPENHOI_CLIMATE_CATCH_UP";

	/// <summary>
	/// An enhanced game's: the cloud a land province may hold away from a front before any of it falls as rain, in place
	/// of the original's nought, so that a sky can stay overcast without raining (<c>docs/mechanics/weather.md</c>,
	/// section 1a). Nought, or no define, keeps the original's.
	/// </summary>
	public const string LandRainBar = "OPENHOI_LAND_RAIN_BAR";

	private const long One = CFixedPoint.Scale;

	/// <summary>
	/// The hour's weather, in the original's order: the wind dies where no front is; humidity rises with warmth and
	/// low pressure, five times the terrain's own; cloud gathers where the air is wet for its warmth and thins where not;
	/// rain is twice the cloud over a bar, and without a front burns cloud and humidity off; on land, mud and frost; the
	/// temperature steps toward its target; pressure fills back toward its default; and only then is all of it held to
	/// its range - so what each step reads of the steps before is unclamped.
	/// </summary>
	public static void Update(CGameState state, CProvince province) => Update(state, province, CWeatherDefines.Of(state));

	/// <summary>The hour, with the defines taken once for a pass over every province.</summary>
	public static void Update(CGameState state, CProvince province, CWeatherDefines defines)
	{
		CWeather weather = province.Weather;
		bool land = !province.IsSea;
		bool front = province.WeatherFront is not null;
		long terrainHumidity = province.Terrain?.Humidity.Raw ?? 0;
		long terrainPrecipitation = province.Terrain?.Precipitation.Raw ?? 0;
		long? calm = null;
		// An enhanced game's climate may give its land its own humidity and cloud in place of the terrain's, and any
		// province its own wind in place of the calm (weather.md, section 1a).
		if (ClimateOf(state, province) is { } climate
			&& (climate.Humidity is not null || climate.Precipitation is not null || climate.WindOver(!land) is not null))
		{
			long cold = CSeasonCurve.Cold(state, province);
			if (land)
			{
				terrainHumidity = climate.Humidity?.At(cold) ?? terrainHumidity;
				terrainPrecipitation = climate.Precipitation?.At(cold) ?? terrainPrecipitation;
			}
			calm = climate.WindOver(!land)?.At(cold);
		}

		long wind = weather.WindSpeed.Raw;
		long humidity = weather.Humidity.Raw;
		long pressure = weather.Pressure.Raw;
		long temperature = weather.Temperature.Raw;
		long cloud = weather.CloudCoverage.Raw;
		long muddyness = weather.Muddyness.Raw;
		long frozen = weather.Frozen.Raw;

		if (!front)
		{
			// The original's wind dies away by a quarter an hour; a climate's settles a quarter of the way back to its own.
			wind = calm is { } settled ? wind + (settled - wind) * 250 / One : wind * 750 / One;
		}

		// Humidity.
		long warmth = Math.Max(temperature, 0);
		long cap;
		if (land)
		{
			cap = terrainHumidity * 5000 / One;
		}
		else
		{
			cap = 5000;
			warmth += 10000;
		}
		if (humidity >= One)
		{
			warmth = warmth * One / humidity;
		}
		long min = defines.PressureMin;
		long max = defines.PressureMax;
		long low = max == min ? 0 : (pressure - min) * One / (max - min);
		humidity += (One - low) * warmth / One * cap / One;

		// Cloud: this hour's humidity against last hour's temperature.
		long ratio = temperature > 0 ? humidity * One / temperature * 10 : humidity;
		long bar = 50000 - terrainPrecipitation - (land ? 30000 : 0);
		if (ratio >= bar && humidity > 0)
		{
			cloud += front ? 100 : 200;
		}
		else
		{
			cloud -= 50;
		}

		// Precipitation.
		long precipitation = 0;
		long rainBar = land ? (front ? 250 : defines.LandRainBar) : 500;
		if (cloud > rainBar)
		{
			precipitation = 2000 * (cloud - rainBar) / One;
		}
		if (!front)
		{
			cloud -= precipitation * 200 / One;
			humidity -= 10000 * precipitation / One;
		}

		// Mud and frost, on land: last hour's temperature and frost, this hour's rain.
		if (land)
		{
			long infrastructure = CSupplyFigures.EffectiveInfrastructure(province);
			if (precipitation > 500 || (frozen > 0 && temperature >= -5000))
			{
				muddyness += (One - infrastructure) * 50 / One;
			}
			else
			{
				muddyness -= Math.Max(infrastructure * 5 / One, 2);
			}
			if (temperature > 15000)
			{
				muddyness -= 5;
			}
			else if (temperature < -5000)
			{
				muddyness = 0;
			}

			long freeze = defines.HourlyFrozenIncrease;
			if (temperature < 0 && precipitation > 250)
			{
				if (temperature < -5000)
				{
					frozen += freeze;
				}
			}
			else if (temperature < -10000 && frozen < 500)
			{
				frozen += 200 * freeze / One;
			}
			else if (temperature < -2000 && frozen < 250)
			{
				frozen += 100 * freeze / One;
			}
			else if (temperature > 0)
			{
				frozen -= defines.HourlyThaw;
			}
		}

		weather.WindSpeed = new CFixedPoint(wind);
		weather.Humidity = new CFixedPoint(humidity);
		weather.CloudCoverage = new CFixedPoint(cloud);
		weather.Precipitation = new CFixedPoint(precipitation);
		weather.Muddyness = new CFixedPoint(muddyness);
		weather.Frozen = new CFixedPoint(frozen);

		// Temperature, toward a target worked out from all of the above, unclamped.
		long target = BaseTemperature(state, province, defines);
		if (defines.ClimateCatchUp > 0 && HasClimate(state, province))
		{
			// An enhanced game's climate goes a share of the way each hour (weather.md, section 1a).
			temperature += (target - temperature) * Math.Min(defines.ClimateCatchUp, One) / One;
		}
		else
		{
			temperature = OriginalStep(state, province, defines, land, temperature, target);
		}
		weather.Temperature = new CFixedPoint(temperature);

		// Pressure fills back toward its default, except at sea under a front.
		if (pressure < defines.PressureDefault && (land || province.WeatherFront is null))
		{
			pressure += defines.PressureStep;
		}
		weather.Pressure = new CFixedPoint(pressure);

		Clamp(weather, defines);
	}

	/// <summary>
	/// The original's step toward the target: 2 on land and 1 at sea, x10 where the target is over 10 degrees away either
	/// way, x5 only where cooling by over 5, x10 again in season 3 while the speed is positive, x2 in season 5 while it is
	/// negative, all times <c>TEMPERATURECHANGESPEED</c>; down where it is above the target and up otherwise.
	/// </summary>
	private static long OriginalStep(CGameState state, CProvince province, CWeatherDefines defines, bool land, long temperature, long target)
	{
		long step = land ? 2 : 1;
		if (target > temperature + 10000)
		{
			step *= 10;
		}
		if (target < temperature - 10000)
		{
			step *= 10;
		}
		else if (target < temperature - 5000)
		{
			step *= 5;
		}
		if (province.Climate == 0)
		{
			province.Climate = CClimate.Of(state, province);
		}
		long speed = defines.TemperatureChangeSpeed;
		if (speed > 0 && province.Climate == 3)
		{
			step *= 10;
		}
		if (speed < 0 && province.Climate == 5)
		{
			step *= 2;
		}
		long delta = step * One * speed / One;
		return temperature + (temperature > target ? -delta : delta);
	}

	/// <summary>
	/// The base of a province's temperature, which the map alone gives: 0.150 of a degree for each step of climate.bmp's
	/// palette index from 100, and its terrain's own temperature (<c>docs/mechanics/weather.md</c>, section 1).
	/// </summary>
	public static CFixedPoint MapBase(int climateIndex, CTerrain? terrain) =>
		new((climateIndex - 100) * 150L + (terrain?.Temperature.Raw ?? 0));

	/// <summary>
	/// The temperature a province is pulled toward: its base, and a season's term - colder still at a high latitude in
	/// winter, with a wind chill on frozen ground below -3 - and night's; then cloud's chill where it is over 10 degrees or
	/// at sea, and four degrees more where it is under 3 and anything falls.
	/// </summary>
	public static long BaseTemperature(CGameState state, CProvince province) =>
		BaseTemperature(state, province, CWeatherDefines.Of(state));

	public static long BaseTemperature(CGameState state, CProvince province, CWeatherDefines defines)
	{
		CWeather weather = province.Weather;
		long target = province.BaseTemperature.Raw;
		if (province.Climate == 0)
		{
			province.Climate = CClimate.Of(state, province);
		}
		long latitude = CDaylight.Latitude(state, province);
		if (AlongTheCurve(state, province, latitude, out long day, out long night))
		{
			// An enhanced game's year as a curve (weather.md, section 1a): the day's figure, the original's wind chill in
			// its winter, then the night's fall.
			target = day;
			if (province.Climate == 5 && target < -3000 && weather.Frozen.Raw >= One)
			{
				// A climate's own wind is in its figures already: only what blows above it chills.
				long chilling = weather.WindSpeed.Raw;
				if (ClimateOf(state, province)?.WindOver(province.IsSea) is { } calm)
				{
					chilling = Math.Max(chilling - calm.At(CSeasonCurve.Cold(state, province)), 0);
				}
				target -= 125 * chilling / One + 5000;
			}
			target -= province.IsNight ? night : 0;
			return AfterTheSeason(target, province, weather, defines);
		}
		switch (province.Climate)
		{
			case 3:
				target += 5000;
				target -= province.IsNight ? 2000 : 0;
				break;
			case 4:
			case 2:
				target += 1000;
				target -= province.IsNight ? 2000 : 0;
				break;
			case 1:
				target -= 1000;
				target -= latitude > 950 ? 1000 : 0;
				target -= latitude > 650 ? 1000 : 0;
				target -= province.IsNight ? 2000 : 0;
				break;
			case 5:
				target -= 4000;
				target -= latitude > 950 ? 2000 : 0;
				target -= latitude > 650 ? 4000 : 0;
				if (target < -3000 && weather.Frozen.Raw >= One)
				{
					target -= 125 * weather.WindSpeed.Raw / One + 5000;
				}
				target -= province.IsNight ? 5000 : 0;
				break;
		}
		return AfterTheSeason(target, province, weather, defines);
	}

	/// <summary>Cloud's chill where it is over 10 degrees or at sea, and four degrees more where it is under 3 and anything falls.</summary>
	private static long AfterTheSeason(long target, CProvince province, CWeather weather, CWeatherDefines defines)
	{
		if (target > 10000 || province.IsSea)
		{
			target -= weather.CloudCoverage.Raw * defines.CloudTemperatureDrop / One;
		}
		if (target < 3000 && weather.Precipitation.Raw > 0)
		{
			target -= 4000;
		}
		return target;
	}

	/// <summary>
	/// Where an enhanced game draws the province's temperature along the year's curve (<see cref="CSeasonCurve"/>), its
	/// target by day and what the night takes off: a climate of <c>map/openhoi_climates.txt</c> under its unit point gives
	/// its day's and its night's temperature at the warmest and the coldest time, each drawn along the curve; otherwise, under the choice <c>smooth_seasons</c>, the original's base and its summer's and winter's
	/// terms, with the winter's cold of the high latitudes, along the curve - and no curve at all where the original has no
	/// season, at a latitude of 250 or less. <c>docs/mechanics/weather.md</c>, section 1a.
	/// </summary>
	public static bool AlongTheCurve(CGameState state, CProvince province, long latitude, out long day, out long night)
	{
		day = 0;
		night = 0;
		if (!state.Rules.Enhanced)
		{
			return false;
		}
		CClimateSeason? climate = ClimateOf(state, province);
		if (climate is not null)
		{
			long cold = CSeasonCurve.Cold(state, province);
			day = CSeasonCurve.Between(climate.SummerDay.Raw, climate.WinterDay.Raw, cold);
			night = day - CSeasonCurve.Between(climate.SummerNight.Raw, climate.WinterNight.Raw, cold);
			return true;
		}
		if (!state.Rules.Chooses(Rules.EChoice.SmoothSeasons))
		{
			return false;
		}
		long baseTemperature = province.BaseTemperature.Raw;
		if (latitude <= 250)
		{
			day = baseTemperature + 5000;
			night = CSeasonCurve.SummerNight;
			return true;
		}
		long winter = -4000 - (latitude > 950 ? 2000 : 0) - (latitude > 650 ? 4000 : 0);
		long coldness = CSeasonCurve.Cold(state, province);
		day = baseTemperature + CSeasonCurve.Between(5000, winter, coldness);
		night = CSeasonCurve.NightFall(coldness);
		return true;
	}

	/// <summary>The climate of the mod's <c>map/openhoi_climates.txt</c> the province is painted with, in an enhanced game; or none.</summary>
	public static CClimateSeason? ClimateOf(CGameState state, CProvince province)
	{
		IReadOnlyList<CClimateSeason?> climates = state.ClimateSeasons;
		return state.Rules.Enhanced && province.ClimateIndex >= 0 && province.ClimateIndex < climates.Count
			? climates[province.ClimateIndex]
			: null;
	}

	private static bool HasClimate(CGameState state, CProvince province) => ClimateOf(state, province) is not null;

	/// <summary>Each figure held to its range, in the original's order.</summary>
	public static void Clamp(CGameState state, CWeather weather) => Clamp(weather, CWeatherDefines.Of(state));

	public static void Clamp(CWeather weather, CWeatherDefines defines)
	{
		weather.WindSpeed = Within(weather.WindSpeed, 0, 200000);
		weather.Temperature = Within(weather.Temperature, -50000, 50000);
		weather.Humidity = Within(weather.Humidity, defines.MinHumidity, defines.MaxHumidity);
		weather.Muddyness = Within(weather.Muddyness, 0, One);
		weather.Frozen = Within(weather.Frozen, 0, One);
		weather.Precipitation = Within(weather.Precipitation, 0, One);
		weather.Pressure = Within(weather.Pressure, defines.PressureMin, defines.PressureMax);
		weather.CloudCoverage = Within(weather.CloudCoverage, 0, One);
	}

	/// <summary>
	/// The picture the weather shows: snow, or a snowstorm in the wind, where it falls and it is under -5; else rain, or
	/// a storm; else overcast, partly cloudy or clear by the cloud - against the six <c>GFX_*_LIMIT</c> defines.
	/// </summary>
	public static EWeatherPicture Picture(CGameState state, CWeather weather) => Picture(weather, CWeatherDefines.Of(state));

	public static EWeatherPicture Picture(CWeather weather, CWeatherDefines defines)
	{
		long rain = weather.Precipitation.Raw;
		long wind = weather.WindSpeed.Raw;
		long cloud = weather.CloudCoverage.Raw;
		if (rain > defines.SnowLimit && weather.Temperature.Raw < -5000)
		{
			return wind > defines.SnowStormLimit ? EWeatherPicture.Snowstorm : EWeatherPicture.Snow;
		}
		if (rain > defines.RainLimit)
		{
			return wind > defines.StormLimit ? EWeatherPicture.Storm : EWeatherPicture.Rain;
		}
		if (cloud > defines.CloudLimit)
		{
			return EWeatherPicture.Overcast;
		}
		return cloud > defines.PartialCloudLimit ? EWeatherPicture.PartlyCloudy : EWeatherPicture.Clear;
	}

	private static CFixedPoint Within(CFixedPoint value, long least, long most)
	{
		return new CFixedPoint(Math.Clamp(value.Raw, least, Math.Max(least, most)));
	}
}
