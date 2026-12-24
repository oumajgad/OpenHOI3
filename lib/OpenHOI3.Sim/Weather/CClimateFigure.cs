namespace OpenHOI3.Sim.Weather;

/// <summary>
/// One of a climate's weather figures beside its temperatures, in thousandths: what it is at the warmest and at the
/// coldest time of the year, drawn between them along the year's curve as the temperatures are, and where the climate
/// gives one, what it is in mid-spring or mid-autumn, half way along the curve, so that a season between may be wetter
/// or drier than both (<c>docs/mechanics/weather.md</c>, section 1a).
/// </summary>
/// <param name="Summer">The figure at the warmest of the year, mid-July in the north.</param>
/// <param name="Winter">The figure at the coldest, mid-January in the north.</param>
/// <param name="Spring">The figure half way from the coldest to the warmest, mid-April in the north; none for the mean.</param>
/// <param name="Autumn">The figure half way back, mid-October in the north; none for the mean.</param>
public sealed record CClimateFigure(long Summer, long Winter, long? Spring = null, long? Autumn = null)
{
	/// <summary>The figure on a day as cold as <paramref name="cold"/>, 0 for the warmest and 1000 for the coldest.</summary>
	public long At(long cold) => CSeasonCurve.Between(Summer, Winter, cold);

	/// <summary>
	/// The figure on a day as cold as <paramref name="cold"/>, in the half of the year <paramref name="warming"/> says:
	/// toward the warmest, or toward the coldest. Where the climate gives that half's middle figure it is drawn from the
	/// summer's to it and on to the winter's, each along its half of the curve; else, or with no half, as
	/// <see cref="At(long)"/>.
	/// </summary>
	public long At(long cold, bool? warming)
	{
		long? middle = warming switch { true => Spring, false => Autumn, null => null };
		if (middle is not { } between)
		{
			return At(cold);
		}
		long half = CFixedPoint.Scale / 2;
		return cold <= half
			? Summer + (between - Summer) * cold / half
			: between + (Winter - between) * (cold - half) / half;
	}

	/// <summary>The figure for the province's day.</summary>
	public long At(CGameState state, Provinces.CProvince province) =>
		At(CSeasonCurve.Cold(state, province), CSeasonCurve.Warming(state, province));
}
