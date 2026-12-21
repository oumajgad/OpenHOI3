using System.Collections.Generic;
using OpenHOI3.Content.Clausewitz;
using OpenHOI3.Content.Definitions;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Combat;

namespace OpenHOI3.Tests.Content;

/// <summary>
/// The reading of <c>common/combat_tactics.txt</c>, against
/// <c>docs/mechanics/landcombat.md</c>, section 11. The text is written here in the
/// file's own shape and is not a copy of it.
/// </summary>
public class CombatTacticReaderTests
{
	private readonly List<string> _warnings = new();

	private List<CCombatTactic> Read(string text)
	{
		return CCombatTacticReader.Read(ClausewitzParser.Parse(text), _warnings.Add);
	}

	[Fact]
	public void Tactics_are_numbered_from_one_in_the_order_of_the_file()
	{
		List<CCombatTactic> tactics = Read(@"
			tactic_first = { base = 15 picture = attack attacker = 0.05 }
			tactic_second = { base = 1 aggressiveness = -1 combat_width = -5 defender = 0.25 movement_speed = -0.45 }
		");

		Assert.Equal(2, tactics.Count);
		Assert.Equal(1, tactics[0].Number);
		Assert.Equal("tactic_first", tactics[0].Name);
		Assert.Equal("attack", tactics[0].Picture);
		Assert.Equal(CFixedPoint.Parse("15"), tactics[0].Base);
		Assert.Equal(CFixedPoint.Parse("0.05"), tactics[0].Attacker);
		Assert.Null(tactics[0].Condition);
		Assert.Equal(2, tactics[1].Number);
		Assert.Equal(CFixedPoint.Parse("-1"), tactics[1].Aggressiveness);
		Assert.Equal(CFixedPoint.Parse("-5"), tactics[1].Width);
		Assert.Equal(CFixedPoint.Parse("0.25"), tactics[1].Defender);
		Assert.Equal(CFixedPoint.Parse("-0.45"), tactics[1].Speed);
		Assert.Empty(_warnings);
	}

	[Fact]
	public void What_counters_a_tactic_may_be_declared_after_it()
	{
		List<CCombatTactic> tactics = Read(@"
			tactic_assault = { countered_by = tactic_counterattack }
			tactic_counterattack = { }
		");

		Assert.Equal(2, tactics[0].CounteredByNumber);
		Assert.Equal(0, tactics[1].CounteredByNumber);
	}

	[Fact]
	public void A_trigger_is_read_with_its_groups()
	{
		List<CCombatTactic> tactics = Read(@"
			tactic_blitz = {
				trigger = {
					is_attacker = yes
					has_armour_unit = yes
					OR = { skill = 3 trait = panzer_leader skill_advantage = 2 }
					NOT = { reserves = no }
					frontage_full = no
				}
			}
		");

		CCombatCondition trigger = tactics[0].Condition!;
		Assert.Equal(ECombatCondition.All, trigger.Kind);
		Assert.Equal(5, trigger.Children.Count);
		Assert.Equal(ECombatCondition.IsAttacker, trigger.Children[0].Kind);
		Assert.True(trigger.Children[0].Wanted);
		Assert.Equal(ECombatCondition.HasArmourUnit, trigger.Children[1].Kind);
		CCombatCondition any = trigger.Children[2];
		Assert.Equal(ECombatCondition.Any, any.Kind);
		Assert.Equal(ECombatCondition.Skill, any.Children[0].Kind);
		Assert.Equal(3, any.Children[0].Amount);
		Assert.Equal(ECombatCondition.Trait, any.Children[1].Kind);
		Assert.Equal("panzer_leader", any.Children[1].Name);
		Assert.Equal(ECombatCondition.SkillAdvantage, any.Children[2].Kind);
		Assert.Equal(2, any.Children[2].Amount);
		Assert.Equal(ECombatCondition.None, trigger.Children[3].Kind);
		Assert.False(trigger.Children[3].Children[0].Wanted);
		Assert.Equal(ECombatCondition.FrontageFull, trigger.Children[4].Kind);
		Assert.False(trigger.Children[4].Wanted);
		Assert.Empty(_warnings);
	}

	[Fact]
	public void A_key_or_a_condition_nothing_understands_is_reported()
	{
		List<CCombatTactic> tactics = Read(@"
			tactic_odd = {
				wobble = 3
				trigger = { is_attacker = yes has_cavalry = yes }
			}
		");

		// Each at the file and the line it is on (logs.md, section 4).
		Assert.Contains(_warnings, warning => warning.StartsWith("common/combat_tactics.txt:3: 'wobble'"));
		Assert.Contains(_warnings, warning => warning.StartsWith("common/combat_tactics.txt:4: 'has_cavalry = yes'"));
		Assert.Equal(ECombatCondition.Never, tactics[0].Condition!.Children[1].Kind);
	}

	[Fact]
	public void A_tactic_declared_twice_keeps_its_first_declaration()
	{
		List<CCombatTactic> tactics = Read(@"
			tactic_same = { base = 1 }
			tactic_same = { base = 9 }
		");

		Assert.Single(tactics);
		Assert.Equal(CFixedPoint.Parse("1"), tactics[0].Base);
		Assert.Contains(_warnings, warning => warning.Contains("more than once"));
	}

	[Fact]
	public void An_enhanced_games_tactics_at_sea_take_the_lands_keys_but_its_width_pace_front_reserves_and_brigades()
	{
		List<CCombatTactic> tactics = CCombatTacticReader.Read(ClausewitzParser.Parse(@"
			naval_one = { base = 10 picture = attack attacker = 0.1 defender = -0.05 countered_by = naval_two
				trigger = { is_attacker = yes skill = 2 OR = { reserves = yes is_convoy = no } } }
			naval_two = { base = 5 aggressiveness = 1 combat_width = 50 movement_speed = 0.5
				trigger = { frontage_full = yes } }
		"), _warnings.Add, CCombatTacticReader.NavalTacticFile, atSea: true);

		Assert.Equal(2, tactics.Count);
		Assert.Equal(CFixedPoint.Parse("0.1"), tactics[0].Attacker);
		Assert.Equal(CFixedPoint.Parse("-0.05"), tactics[0].Defender);
		Assert.Equal(2, tactics[0].CounteredByNumber);
		// Nothing a battle at sea has not is kept, and each is told.
		Assert.Equal(CFixedPoint.Zero, tactics[1].Width);
		Assert.Equal(CFixedPoint.Zero, tactics[1].Speed);
		Assert.Equal(4, _warnings.Count);
		Assert.Contains(_warnings, warning => warning.StartsWith("common/openhoi_naval_tactics.txt:3: 'reserves = yes (a land battle's)'"));
		Assert.Contains(_warnings, warning => warning.StartsWith("common/openhoi_naval_tactics.txt:4: 'combat_width (a land battle's)'"));
		Assert.Contains(_warnings, warning => warning.StartsWith("common/openhoi_naval_tactics.txt:4: 'movement_speed (a land battle's)'"));
		Assert.Contains(_warnings, warning => warning.StartsWith("common/openhoi_naval_tactics.txt:5: 'frontage_full = yes (a land battle's)'"));

		// The same text read as a land battle's file tells nothing.
		_warnings.Clear();
		CCombatTacticReader.Read(ClausewitzParser.Parse(@"
			naval_one = { base = 10 trigger = { OR = { reserves = yes is_convoy = no } } }
			naval_two = { base = 5 combat_width = 50 movement_speed = 0.5 trigger = { frontage_full = yes } }
		"), _warnings.Add);
		Assert.Empty(_warnings);
	}

	[Fact]
	public void A_tactic_at_sea_asks_the_night_torpedoes_and_technologies_and_may_free_the_torpedoes()
	{
		const string Text = @"
			torpedo_attack = { base = 10 openhoi_torpedoes = yes trigger = { has_torpedoes = yes } }
			starshells = { base = 10 trigger = { is_night = yes NOT = { technology = { small_warship_surface_radar = 2 } } } }
			smoke_screen = { base = 10 trigger = { NOT = { enemy_technology = { mediumwarship_surface_radar = 3 largewarship_surface_radar = 0.5 } } }
				openhoi_cancelled_by = { enemy_technology = { largewarship_surface_radar = 3 } } }
		";
		List<CCombatTactic> tactics = CCombatTacticReader.Read(ClausewitzParser.Parse(Text), _warnings.Add,
			CCombatTacticReader.NavalTacticFile, atSea: true);

		Assert.True(tactics[0].Torpedoes);
		Assert.False(tactics[1].Torpedoes);
		CCombatCondition cancel = Assert.Single(Assert.Single(tactics[2].CancelledBy!.Children).Children);
		Assert.Equal((ECombatCondition.EnemyTechnology, "largewarship_surface_radar", 3), (cancel.Kind, cancel.Name, cancel.Amount));
		Assert.Null(tactics[0].CancelledBy);
		Assert.Equal(ECombatCondition.HasTorpedoes, Assert.Single(tactics[0].Condition!.Children).Kind);
		Assert.Equal(ECombatCondition.IsNight, tactics[1].Condition!.Children[0].Kind);
		CCombatCondition radar = Assert.Single(Assert.Single(tactics[1].Condition!.Children[1].Children).Children);
		Assert.Equal((ECombatCondition.Technology, "small_warship_surface_radar", 2), (radar.Kind, radar.Name, radar.Amount));
		CCombatCondition enemy = Assert.Single(Assert.Single(tactics[2].Condition!.Children).Children);
		Assert.Equal(ECombatCondition.EnemyTechnology, enemy.Children[0].Kind);
		Assert.Equal(3, enemy.Children[0].Amount);
		// A level that is no whole number never holds, and is told.
		Assert.Equal(ECombatCondition.Never, enemy.Children[1].Kind);
		Assert.Contains(_warnings, warning => warning.Contains("'enemy_technology = { largewarship_surface_radar = 0.5 }'"));
		Assert.Single(_warnings);

		// In a land battle's file none of them is known: each is told and never holds.
		_warnings.Clear();
		List<CCombatTactic> land = CCombatTacticReader.Read(ClausewitzParser.Parse(Text), _warnings.Add);
		Assert.False(land[0].Torpedoes);
		Assert.Equal(ECombatCondition.Never, land[1].Condition!.Children[0].Kind);
		Assert.Null(land[2].CancelledBy);
		Assert.Equal(6, _warnings.Count);
	}
}
