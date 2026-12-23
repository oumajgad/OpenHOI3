using System.Collections.Generic;
using OpenHOI3.Content.Clausewitz;
using OpenHOI3.Content.Map;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Weather;

namespace OpenHOI3.Tests.Content;

/// <summary><c>map/openhoi_climates.txt</c>, read as <c>docs/mechanics/weather.md</c>, section 1a, has it.</summary>
public class ClimateSeasonReaderTests
{
	[Fact]
	public void Each_climate_is_kept_under_its_index_with_its_summer_and_winter()
	{
		var problems = new List<string>();
		IReadOnlyList<CClimateSeason?> climates = CClimateSeasonReader.Read(ClausewitzParser.Parse(
			"# the north\n"
			+ "subarctic = { index = 22 summer = 14.5 winter = -18 }\n"
			+ "tropical = { index = 255 summer = 27.25 winter = 26.5 }\n"), problems.Add);

		Assert.Empty(problems);
		Assert.Equal(256, climates.Count);
		Assert.Equal(new CClimateSeason("subarctic", 22, CFixedPoint.Parse("14.5"), CFixedPoint.FromInt(-18)), climates[22]);
		Assert.Equal(CFixedPoint.Parse("26.5"), climates[255]!.Winter);
		Assert.Null(climates[23]);
	}

	[Fact]
	public void A_fault_is_reported_and_the_climate_passed_over_or_the_key_left_out()
	{
		var problems = new List<string>();
		IReadOnlyList<CClimateSeason?> climates = CClimateSeasonReader.Read(ClausewitzParser.Parse(
			"a = { index = 300 summer = 1 winter = 0 }\n"           // no such palette index
			+ "b = { index = 5 summer = warm winter = 0 }\n"        // no number
			+ "c = { index = 6 summer = 10 }\n"                     // no winter
			+ "d = { index = 7 summer = 10 winter = 0 colour = 3 }\n" // a key nothing reads: reported, the climate kept
			+ "e = { index = 7 summer = 20 winter = 5 }\n"          // the index again: the first is kept
			+ "stray = 4\n"), problems.Add);

		Assert.Equal(6, problems.Count);
		Assert.Null(climates[5]);
		Assert.Null(climates[6]);
		Assert.Equal("d", climates[7]!.Name);
	}
}
