using OpenHOI3.Sim.Countries;
using OpenHOI3.Sim.Intelligence;
using OpenHOI3.Sim.Provinces;
using OpenHOI3.Sim.Economy;
using OpenHOI3.Sim.Rules;
using OpenHOI3.Sim.Transport;
using OpenHOI3.Sim.Units;

namespace OpenHOI3.Sim.Combat;

/// <summary>
/// An enhanced game's choice <c>port_strike_surprise</c>: a port strike from carriers the bombed country does not see -
/// or, at less, from airfields its radar does not cover - may take its port by surprise, as a strike on ships at sea
/// may (<c>docs/mechanics/bombing.md</c>, section 9). The original rolls the naval surprise only in a bombing of ships,
/// and over an enemy's port a bombing is of the ground.
/// </summary>
public static class CPortStrikeSurprise
{
	public const string Chance = "OPENHOI_PORT_STRIKE_SURPRISE_CHANCE";
	public const string Bonus = "OPENHOI_PORT_STRIKE_SURPRISE_BONUS";
	public const string Rounds = "OPENHOI_PORT_STRIKE_SURPRISE_ROUNDS";

	/// <summary>The share of the chance land-based bombers roll at; a quarter where a mod gives none.</summary>
	public const string LandShare = "OPENHOI_PORT_STRIKE_LAND_SURPRISE_SHARE";
	private const long DefaultLandShare = 250;

	/// <summary>The province intelligence at which a country sees a carrier fleet: where its map draws a unit.</summary>
	public const int SeenAt = 2;

	/// <summary>Whether the side is the bombers of a port strike the choice covers: every unit of it on a port strike.</summary>
	public static bool Covers(CGameState state, CCombat bombing, CCombatSide side)
	{
		if (!state.Rules.Enhanced || !state.Rules.Chooses(EChoice.PortStrikeSurprise)
			|| bombing.Kind != ECombatKind.GroundBombing || !side.IsAttacker || side.Units.Count == 0)
		{
			return false;
		}
		foreach (CUnit unit in side.Units)
		{
			if (unit.Order != EUnitOrder.PortStrike)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// The chance in a hundred, in thousandths, that the bombers roll for it; nothing where they may not. Carriers the
	/// port's holder knows the sea of at <see cref="SeenAt"/> or better roll nothing. A strike with a unit that is not a
	/// carrier's air group flown off its carrier - land-based bombers - rolls only where none of the bombed side's radar
	/// covers the port (<see cref="CRadarCover.Level"/>), and at <see cref="LandShare"/> of the chance.
	/// </summary>
	public static long ChanceOf(CGameState state, CCombat bombing, CCombatSide side)
	{
		CDefines defines = state.Defines;
		long chance = Figure(defines, Chance, CBomberModifiers.SurpriseChance);
		CProvince port = state.Province(bombing.Province);
		CCountryTag? holder = port.Controller;
		bool landBased = false;
		foreach (CUnit unit in side.Units)
		{
			if (!CCarriers.IsCarrierAirGroup(unit) || unit.CarriedBy?.Unit is not { } fleet)
			{
				landBased = true;
				continue;
			}
			if (holder is { } seer && CProvinceIntel.Level(state, state.Province(fleet.Location), seer) >= SeenAt)
			{
				return 0;
			}
		}
		if (!landBased)
		{
			return chance;
		}
		CCombatSide bombed = side.IsAttacker ? bombing.Defender : bombing.Attacker;
		if (CRadarCover.Level(state, port, bombed) > 0)
		{
			return 0;
		}
		string military = CManpower.MilitarySection;
		long share = defines.Has(military, LandShare) ? defines[military, LandShare].Raw : DefaultLandShare;
		return chance * share / CFixedPoint.Scale;
	}

	/// <summary>The define of ours, or the naval surprise's where a mod gives none.</summary>
	public static long Figure(CDefines defines, string ours, string sea)
	{
		string military = CManpower.MilitarySection;
		return defines[military, defines.Has(military, ours) ? ours : sea].Raw;
	}
}
