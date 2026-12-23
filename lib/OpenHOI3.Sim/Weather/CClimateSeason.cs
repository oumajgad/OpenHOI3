namespace OpenHOI3.Sim.Weather;

/// <summary>
/// One climate of an enhanced game's <c>map/openhoi_climates.txt</c>: the palette index of <c>climate.bmp</c> it is
/// painted with, and the day's mean temperature of its warmest and its coldest time of the year, which a province painted
/// with it is pulled toward along the year's curve in place of the original's base and season
/// (<c>docs/mechanics/weather.md</c>, section 1a).
/// </summary>
/// <param name="Name">The climate's key in the file, for a report and a tooltip.</param>
/// <param name="Index">The palette index of <c>climate.bmp</c> it stands for, 0 to 255.</param>
/// <param name="Summer">The day's mean at the warmest of the year, mid-July in the north.</param>
/// <param name="Winter">The day's mean at the coldest of the year, mid-January in the north.</param>
public sealed record CClimateSeason(string Name, int Index, CFixedPoint Summer, CFixedPoint Winter);
