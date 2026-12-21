using OpenHOI3.Sim;
using OpenHOI3.Sim.Rules;

namespace OpenHOI3.Interface.Text;

/// <summary>
/// How a ship's firing distance is written on a card and in a technology's tooltip. The original writes it there as it
/// stands, cut to one place with "km" after it - a destroyer's <c>distance = 0.065</c> as 0.0 km - where the build
/// lists show a hundred times it, 6. With the enhanced fix <c>distance_in_km</c> it is a hundred times it to one place
/// in all three, the lists too - 6.5 - so that every place shows the same figure, a part of a kilometre with it; the
/// torpedoes' range is written as the guns' distance is.
/// See <c>docs/mechanics/navalcombat.md</c>, section 5.1.
/// </summary>
public static class CShipDistanceText
{
	/// <summary>Whether distances are written a hundredfold: the fix's game.</summary>
	public static bool Hundredfold(CGameState state) => state.Rules.Has(EFix.DistanceInKm);

	/// <summary>The figure in thousandths and the places it is written to: as it stands, or a hundredfold - each to one place.</summary>
	public static (long Raw, int Places) Shown(CGameState state, long raw)
	{
		return Hundredfold(state) ? (raw * 100, 1) : (raw, 1);
	}

	/// <summary>A distance as a card writes it, the unit's word left to the caller.</summary>
	public static string Format(CGameState state, CFixedPoint value)
	{
		(long raw, int places) = Shown(state, value.Raw);
		return CNumberText.Format(new CFixedPoint(raw), places);
	}
}
