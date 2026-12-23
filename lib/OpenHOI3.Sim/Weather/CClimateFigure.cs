namespace OpenHOI3.Sim.Weather;

/// <summary>
/// One of a climate's weather figures beside its temperatures, in thousandths: what it is at the warmest and at the
/// coldest time of the year, drawn between them along the year's curve as the temperatures are
/// (<c>docs/mechanics/weather.md</c>, section 1a).
/// </summary>
/// <param name="Summer">The figure at the warmest of the year, mid-July in the north.</param>
/// <param name="Winter">The figure at the coldest, mid-January in the north.</param>
public sealed record CClimateFigure(long Summer, long Winter)
{
	/// <summary>The figure on a day as cold as <paramref name="cold"/>, 0 for the warmest and 1000 for the coldest.</summary>
	public long At(long cold) => CSeasonCurve.Between(Summer, Winter, cold);
}
