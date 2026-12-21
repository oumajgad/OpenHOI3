using System;
using System.Collections.Generic;
using System.IO;
using OpenHOI3.Content.Clausewitz;
using OpenHOI3.Sim;
using OpenHOI3.Sim.Combat;

namespace OpenHOI3.Content.Definitions;

/// <summary>
/// Reads <c>common/combat_tactics.txt</c>: a block for each tactic, numbered from 1 in
/// the order of the file, with what it weighs, whom it suits, what counters it, what it
/// does to a battle and the <c>trigger</c> a side has to meet to pick it. See
/// <c>docs/mechanics/landcombat.md</c>, section 11.
///
/// The original logs a key it does not know and goes on. So does this; and a condition
/// of a <c>trigger</c> that is not understood is reported and never holds, so that a
/// tactic is not handed out on the strength of a test nothing made.
///
/// An enhanced game's tactics at sea are read from <c>common/openhoi_naval_tactics.txt</c> by the same rules
/// (<see cref="ReadNaval"/>): a file of ours, which the original never opens. A battle at sea has no width and no pace, so
/// <c>combat_width</c> and <c>movement_speed</c> are told there as keys not understood, and so are the conditions that ask
/// of a front, reserves or brigades. <c>docs/mechanics/navalcombat.md</c>, section 3.1.
/// </summary>
public static class CCombatTacticReader
{
	private const string TacticFile = "common/combat_tactics.txt";

	/// <summary>An enhanced game's tactics for a battle at sea.</summary>
	public const string NavalTacticFile = "common/openhoi_naval_tactics.txt";

	/// <summary>A tactic at sea's key under which its side's surface ships fire their torpedoes (<see cref="CCombatTactic.Torpedoes"/>).</summary>
	public const string TorpedoesKey = "openhoi_torpedoes";

	/// <summary>A tactic at sea's condition block under which it adds nothing (<see cref="CCombatTactic.CancelledBy"/>).</summary>
	public const string CancelledByKey = "openhoi_cancelled_by";

	public static List<CCombatTactic> Read(CDirectorySettings directories, Action<string>? warn = null)
	{
		return ReadFile(directories, TacticFile, false, warn);
	}

	/// <summary>An enhanced game's tactics at sea, or none where no layer has the file.</summary>
	public static List<CCombatTactic> ReadNaval(CDirectorySettings directories, Action<string>? warn = null)
	{
		return ReadFile(directories, NavalTacticFile, true, warn);
	}

	private static List<CCombatTactic> ReadFile(CDirectorySettings directories, string file, bool atSea, Action<string>? warn)
	{
		warn ??= CDiagnostics.Problem;
		var tactics = new List<CCombatTactic>();
		string path = directories.Resolve(file);
		if (!File.Exists(path))
		{
			return tactics;
		}

		ClausewitzNode root;
		try
		{
			root = ClausewitzParser.ParseFile(path);
		}
		catch (Exception e)
		{
			warn(CDiagnostics.Located(path, 0, $"could not be read: {e.Message}"));
			return tactics;
		}
		return Read(root, warn, path, atSea);
	}

	/// <summary>The tactics of a file already parsed; <paramref name="atSea"/> for an enhanced game's at sea.</summary>
	public static List<CCombatTactic> Read(ClausewitzNode root, Action<string>? warn = null, string file = TacticFile,
		bool atSea = false)
	{
		warn ??= CDiagnostics.Problem;
		var tactics = new List<CCombatTactic>();
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		Action<string> report = warn;
		void UnknownKey(ClausewitzNode entry, string text) =>
			report(CDiagnostics.Located(file, entry.Line, $"'{text}' is a key of a tactic that is not understood"));
		void UnknownCondition(ClausewitzNode entry, string text) => report(CDiagnostics.Located(file, entry.Line,
			$"'{text}' is a condition of a tactic's trigger block that is not understood and never holds"));
		foreach (ClausewitzNode block in root.Children)
		{
			if (block.Key is null || !block.IsBlock)
			{
				continue;
			}
			if (!names.Add(block.Key))
			{
				warn(CDiagnostics.Located(file, block.Line,
					$"the tactic '{block.Key}' is declared more than once; the first declaration stands"));
				continue;
			}

			CCombatCondition? condition = null;
			string picture = "";
			string counteredBy = "";
			bool torpedoes = false;
			CCombatCondition? cancelledBy = null;
			var figures = new Dictionary<string, CFixedPoint>(StringComparer.OrdinalIgnoreCase);
			foreach (ClausewitzNode entry in block.Children)
			{
				if (entry.Key is null)
				{
					continue;
				}
				string key = entry.Key.ToLowerInvariant();
				switch (key)
				{
					case "trigger" when entry.IsBlock:
						condition = CCombatConditionReader.ReadGroup(entry, ECombatCondition.All, UnknownCondition, atSea);
						break;
					case "picture":
						picture = entry.Value ?? "";
						break;
					case "countered_by":
						counteredBy = entry.Value ?? "";
						break;
					case TorpedoesKey when atSea && entry.Value is { } yesNo
						&& (yesNo.Equals("yes", StringComparison.OrdinalIgnoreCase) || yesNo.Equals("no", StringComparison.OrdinalIgnoreCase)):
						torpedoes = yesNo.Equals("yes", StringComparison.OrdinalIgnoreCase);
						break;
					case CancelledByKey when atSea && entry.IsBlock:
						cancelledBy = CCombatConditionReader.ReadGroup(entry, ECombatCondition.All, UnknownCondition, atSea);
						break;
					case "combat_width" when atSea:
					case "movement_speed" when atSea:
						UnknownKey(entry, $"{entry.Key} (a land battle's)");
						break;
					case "base":
					case "aggressiveness":
					case "combat_width":
					case "attacker":
					case "defender":
					case "movement_speed":
						if (CFixedPoint.TryParse(entry.Value, out CFixedPoint figure))
						{
							figures[key] = figure;
						}
						else
						{
							UnknownKey(entry, $"{entry.Key} = {entry.Value}");
						}
						break;
					default:
						UnknownKey(entry, entry.Key);
						break;
				}
			}

			tactics.Add(new CCombatTactic(block.Key, tactics.Count + 1)
			{
				Picture = picture,
				Torpedoes = torpedoes,
				CancelledBy = cancelledBy,
				CounteredBy = counteredBy,
				Base = figures.GetValueOrDefault("base"),
				Aggressiveness = figures.GetValueOrDefault("aggressiveness"),
				Width = figures.GetValueOrDefault("combat_width"),
				Attacker = figures.GetValueOrDefault("attacker"),
				Defender = figures.GetValueOrDefault("defender"),
				Speed = figures.GetValueOrDefault("movement_speed"),
				Condition = condition,
			});
		}

		// The game state's link knows no file or line, so what it says is placed in the file alone.
		CCombatTactics.Link(tactics, text => report(CDiagnostics.Located(file, 0, text)));
		return tactics;
	}
}
