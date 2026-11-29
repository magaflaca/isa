using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using IsaClient.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.UI.Chat;

namespace IsaClient.Community;

public static class CommandAutocomplete
{
	private sealed class Suggestion
	{
		public string Text;

		public readonly List<string> Options = new List<string>();

		public readonly List<bool> Words = new List<bool>();

		public string Usage;

		public void Add(string option, bool word)
		{
			foreach (string existing in Options)
			{
				if (string.Equals(existing, option, StringComparison.OrdinalIgnoreCase))
				{
					return;
				}
			}
			Options.Add(option);
			Words.Add(word);
		}
	}

	private sealed class Candidate
	{
		public string Text;

		public bool Word;

		public double Score;

		public int Order;
	}

	private sealed class Entry
	{
		public string Text;

		public string Server;

		public int Count;

		public long Last;
	}

	[Setting("NoCommandAutocomplete")]
	public static bool NoClient;

	[Setting("NoServerCommandAutocomplete")]
	public static bool NoServer;

	[Setting("NoSmartAutocomplete")]
	public static bool NoLearning;

	private static bool Smart => !NoLearning;

	private const int MaxEntries = 400;

	private const int MaxLineLength = 150;

	private static readonly string[] ServerUsages = new string[]
	{
		"login [password]",
		"login <username> <password>",
		"register <password>",
		"logout",
		"password <oldpassword> <newpassword>",
		"help [command/page]",
		"playing|online|who [-i]",
		"me <text>",
		"party|p <team chat text>",
		"whisper|w|tell|pm|dm <player> <message>",
		"reply|r <message>",
		"wallow|wa",
		"rules",
		"motd",
		"spawn",
		"home",
		"warp [name]",
		"warp list [page]",
		"warp add <name>",
		"warp del <name>",
		"warp hide <name> <true/false>",
		"warp send <player> <warpname>",
		"tp <player> [player 2]",
		"tphere <player|*>",
		"tpnpc <npc>",
		"tppos <tile x> <tile y>",
		"tpallow",
		"pos [player]",
		"death",
		"pvpdeath",
		"alldeath",
		"allpvpdeath",
		"bossdamage",
		"accountinfo|ai <username>",
		"aliases <command or alias>",
		"sync",
		"respawn [player]",
		"kick <player> [reason]",
		"ban add <target> [reason] [duration] [flags]",
		"ban del <ticket number>",
		"ban list [page]",
		"ban details <ticket number>",
		"ban help [command]",
		"mute|unmute <player> [reason]",
		"user add <username> <password> <group>",
		"user del <username>",
		"user password <username> <newpassword>",
		"user group <username> <newgroup>",
		"user help",
		"userinfo|ui <player>",
		"tempgroup <username> <new group> [time]",
		"group add <group name> [permissions]",
		"group del <group name>",
		"group addperm <group name> <permissions...>",
		"group delperm <group name> <permissions...>",
		"group listperm <group name> [page]",
		"group list [page]",
		"group parent <group name> [new parent group name]",
		"group prefix <group name> [new prefix]",
		"group suffix <group name> [new suffix]",
		"group color <group name> [rrr,ggg,bbb]",
		"group rename <group> <new name>",
		"group help",
		"su",
		"sudo <command>",
		"broadcast|bc|say <message>",
		"item|i <item name/id> [item amount] [prefix id/name]",
		"give|g <item type/id> <player> [item amount] [prefix id/name]",
		"buff <buff id/name> [time in seconds]",
		"gbuff|buffplayer <player> <buff id/name> [time in seconds]",
		"heal [player]",
		"godmode|god [player]",
		"kill|slay <player>",
		"slap <player> [damage]",
		"annoy <player> [seconds]",
		"rocket <player>",
		"firework <player> [red/green/blue/yellow]",
		"spawnboss|sb <boss type> [amount]",
		"spawnmob|sm <mob type> [amount]",
		"butcher [mob type]",
		"renamenpc <guide, nurse, etc.> <newname>",
		"maxspawns <count/default/superfast>",
		"spawnrate <rate/default/fast>",
		"clear <item/npc/projectile> [radius]",
		"clearangler [player]",
		"time <day/night/noon/midnight/hh:mm>",
		"wind <speed in mph>",
		"worldevent <meteor/fullmoon/bloodmoon/eclipse/invasion/sandstorm/rain/lanternsnight/meteorshower>",
		"worldevent invasion [invasion type] [invasion wave]",
		"worldmode|gamemode <normal/expert/master/journey>",
		"hardmode",
		"evil <corruption/crimson>",
		"grow <tree/epictree/mushroom/cactus/herb/palm/...>",
		"forcehalloween",
		"forcexmas",
		"antibuild",
		"protectspawn",
		"setspawn",
		"setdungeon",
		"settle",
		"save",
		"worldinfo",
		"serverinfo",
		"region define <name>",
		"region delete <name>",
		"region set <1/2>",
		"region clear",
		"region allow <name> <region>",
		"region remove <name> <region>",
		"region allowg <group> <region>",
		"region removeg <group> <region>",
		"region list [page]",
		"region info <region> [-d] [page]",
		"region protect <name> <true/false>",
		"region z <name> <#>",
		"region resize <region> <u/d/l/r> <amount>",
		"region rename <region> <new name>",
		"region tp <region>",
		"region name [-u] [-z] [-p]",
		"region help",
		"itemban add <item name>",
		"itemban del <item name>",
		"itemban allow <item name> <group name>",
		"itemban disallow <item name> <group name>",
		"itemban list [page]",
		"projban add <proj id>",
		"projban del <id>",
		"projban allow <id> <group>",
		"projban disallow <id> <group name>",
		"projban list [page]",
		"tileban add <tile id>",
		"tileban del <id>",
		"tileban allow <id> <group>",
		"tileban disallow <id> <group name>",
		"tileban list [page]",
		"whitelist <ip[/range]>",
		"overridessc|ossc <player name>",
		"savessc",
		"uploadssc [player]",
		"displaylogs",
		"reload",
		"serverpassword <password>",
		"version",
		"checkupdates",
		"off|exit|stop [reason]",
		"off-nosave|exit-nosave|stop-nosave [reason]",
		"rest listusers [page]",
		"rest destroytokens",
		"setup <code>",
		"dump-reference-data",
		"roll"
	};

	private static List<string> _serverNames;

	private static Dictionary<string, List<string[]>> _serverTemplates;

	private static void EnsureServerTemplates()
	{
		if (_serverTemplates != null)
		{
			return;
		}
		_serverNames = new List<string>();
		_serverTemplates = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (string usage in ServerUsages)
		{
			string[] tokens = SplitUsage(usage);
			foreach (string name in tokens[0].Split('|'))
			{
				if (!_serverTemplates.TryGetValue(name, out List<string[]> list))
				{
					list = new List<string[]>();
					_serverTemplates[name] = list;
					_serverNames.Add(name);
				}
				list.Add(tokens);
			}
		}
	}

	private static string[] SplitUsage(string usage)
	{
		List<string> tokens = new List<string>();
		int depth = 0;
		int start = 0;
		for (int i = 0; i <= usage.Length; i++)
		{
			if (i == usage.Length || (usage[i] == ' ' && depth == 0))
			{
				if (i > start)
				{
					tokens.Add(usage.Substring(start, i - start));
				}
				start = i + 1;
			}
			else if (usage[i] == '<' || usage[i] == '[')
			{
				depth++;
			}
			else if (usage[i] == '>' || usage[i] == ']')
			{
				depth = Math.Max(0, depth - 1);
			}
		}
		return tokens.ToArray();
	}

	private static bool IsLiteral(string token)
	{
		return token.Length > 0 && token[0] != '<' && token[0] != '[';
	}

	private static void AddServerArguments(List<Candidate> candidates, Suggestion s, string text, string before, string word)
	{
		EnsureServerTemplates();
		string[] typed = text.Substring(1).Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		if (typed.Length == 0 || !_serverTemplates.TryGetValue(typed[0], out List<string[]> templates))
		{
			return;
		}
		int complete = word.Length > 0 ? typed.Length - 1 : typed.Length;
		List<string[]> matching = new List<string[]>();
		foreach (string[] template in templates)
		{
			bool ok = true;
			for (int i = 1; i < complete && i < template.Length; i++)
			{
				if (IsLiteral(template[i]) && !string.Equals(template[i], typed[i], StringComparison.OrdinalIgnoreCase))
				{
					ok = false;
					break;
				}
			}
			if (ok)
			{
				matching.Add(template);
			}
		}
		int order = 50;
		if (word.Length > 0)
		{
			foreach (string[] template in matching)
			{
				if (complete < template.Length && IsLiteral(template[complete]) && template[complete].Length > word.Length && template[complete].StartsWith(word, StringComparison.OrdinalIgnoreCase))
				{
					candidates.Add(new Candidate { Text = before + template[complete], Word = true, Order = order++ });
				}
			}
			return;
		}
		List<string> next = new List<string>();
		foreach (string[] template in matching)
		{
			if (complete >= template.Length)
			{
				continue;
			}
			if (IsLiteral(template[complete]))
			{
				if (!next.Contains(template[complete]))
				{
					next.Add(template[complete]);
				}
			}
			else if (matching.Count == 1 || next.Count == 0)
			{
				string rest = string.Join(" ", template, complete, template.Length - complete);
				if (!next.Contains(rest))
				{
					next.Add(rest);
				}
			}
		}
		if (next.Count > 0)
		{
			s.Usage = string.Join(" | ", next);
		}
	}

	private static readonly HashSet<string> Placeholders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"player", "players", "name", "id", "text", "n", "number", "ticks", "message", "folder", "value", "tile", "rate",
		"item", "file", "command", "time", "code", "amount", "x", "y", "link", "second", "seconds", "percent", "npc",
		"projectile", "height", "width", "abbreviation", "rrggbb", "section", "stack", "prefix", "hearts", "path", "port",
		"ip", "key", "uuid", "url", "query", "question", "words", "what", "count", "lines", "speed", "song", "search",
		"character", "type", "style", "seed", "volume", "user", "nick", "language", "lang", "model", "prompt", "times",
		"min", "max", "note", "rotation", "damage", "enemy", "wall", "buff", "idea", "your", "from", "to", "in", "as", "per"
	};

	private static readonly List<Entry> _entries = new List<Entry>();

	private static bool _loaded;

	private static Suggestion _current;

	private static Suggestion _cycle;

	private static string _cycleText;

	private static int _selected;

	private static readonly Color GhostColor = new Color(125, 125, 135);

	private static readonly Color UsageColor = new Color(150, 155, 175);

	private static string HistoryPath => Path.Combine(ClientSettings.IsaClientFolder, "CommandHistory.txt");

	private static string ServerKey
	{
		get
		{
			if (Main.netMode != 1)
			{
				return "local";
			}
			return (Netplay.ServerIPText ?? "").Trim().ToLowerInvariant() + ":" + Netplay.ListenPort;
		}
	}

	private static Suggestion Active
	{
		get
		{
			string text = Main.chatText ?? "";
			if (_cycle != null && text == _cycleText)
			{
				return _cycle;
			}
			_cycle = null;
			if (_current == null || _current.Text != text)
			{
				try
				{
					_current = Compute(text);
				}
				catch (Exception ex)
				{
					ClientLog.LogException(ex);
					_current = new Suggestion { Text = text };
				}
				_selected = 0;
			}
			return _current;
		}
	}

	#region Learning

	public static void Learn(string line)
	{
		try
		{
			line = (line ?? "").Trim();
			if (!Smart || line.Length < 2 || line.Length > MaxLineLength || line.IndexOf('\n') >= 0)
			{
				return;
			}
			string server;
			if (line[0] == '/')
			{
				server = ServerKey;
			}
			else if (line[0] == ChatCommands.CommandSpecifier)
			{
				ChatCommands.EnsureRegistered();
				string head = Head(line);
				if (!CommandRegistry.IsRegistered(head) && Resolve(head) == null)
				{
					return;
				}
				server = "";
			}
			else
			{
				return;
			}
			EnsureLoaded();
			line = CollapseSpaces(line);
			Entry entry = _entries.Find((Entry e) => e.Server == server && string.Equals(e.Text, line, StringComparison.OrdinalIgnoreCase));
			if (entry == null)
			{
				entry = new Entry { Text = line, Server = server };
				_entries.Add(entry);
			}
			entry.Text = line;
			entry.Count++;
			entry.Last = Now;
			if (_entries.Count > MaxEntries)
			{
				_entries.Sort((Entry a, Entry b) => Score(b).CompareTo(Score(a)));
				_entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
			}
			_current = null;
			_headScores = null;
			Save();
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static double Score(Entry entry)
	{
		double hours = Math.Max(0.0, (Now - entry.Last) / 3600.0);
		return Math.Log(1.0 + entry.Count, 2.0) + 2.0 * Math.Exp(-hours / 48.0);
	}

	private static string Head(string line)
	{
		int space = line.IndexOf(' ');
		return (space < 0 ? line.Substring(1) : line.Substring(1, space - 1)).ToLowerInvariant();
	}

	private static string CollapseSpaces(string line)
	{
		while (line.Contains("  "))
		{
			line = line.Replace("  ", " ");
		}
		return line;
	}

	private static void EnsureLoaded()
	{
		if (_loaded)
		{
			return;
		}
		_loaded = true;
		try
		{
			if (!File.Exists(HistoryPath))
			{
				return;
			}
			foreach (string row in File.ReadAllLines(HistoryPath))
			{
				string[] parts = row.Split(new char[1] { '\t' }, 4);
				if (parts.Length == 4 && int.TryParse(parts[0], out int count) && long.TryParse(parts[1], out long last) && parts[3].Length > 1)
				{
					_entries.Add(new Entry { Count = count, Last = last, Server = parts[2], Text = parts[3] });
				}
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static void Save()
	{
		try
		{
			Directory.CreateDirectory(ClientSettings.IsaClientFolder);
			List<string> rows = new List<string>(_entries.Count);
			foreach (Entry entry in _entries)
			{
				rows.Add(entry.Count.ToString(CultureInfo.InvariantCulture) + "\t" + entry.Last.ToString(CultureInfo.InvariantCulture) + "\t" + entry.Server + "\t" + entry.Text);
			}
			File.WriteAllLines(HistoryPath, rows);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static Dictionary<string, double> _headScores;

	private static double HeadScore(char prefix, string head, string server)
	{
		if (!Smart)
		{
			return 0.0;
		}
		if (_headScores == null)
		{
			_headScores = new Dictionary<string, double>();
			foreach (Entry entry in _entries)
			{
				double score = entry.Text.IndexOf(' ') < 0 ? Score(entry) : 0.3 * Score(entry);
				string key = entry.Text[0] + Head(entry.Text);
				foreach (string scope in new string[2] { "*", entry.Server })
				{
					string full = scope + "|" + key;
					_headScores[full] = (_headScores.TryGetValue(full, out double sum) ? sum : 0.0) + score;
				}
			}
		}
		return _headScores.TryGetValue((server ?? "*") + "|" + prefix + head, out double result) ? result : 0.0;
	}

	#endregion

	#region Suggestions

	private static Suggestion Compute(string text)
	{
		Suggestion s = new Suggestion { Text = text };
		if (text.Length == 0 || text.IndexOf('\n') >= 0)
		{
			return s;
		}
		char prefix = text[0];
		if (prefix != ChatCommands.CommandSpecifier && AddEmojis(s, text))
		{
			return s;
		}
		if (prefix != '/' && prefix != ChatCommands.CommandSpecifier)
		{
			return s;
		}
		if ((prefix == '/' && NoServer) || (prefix != '/' && NoClient))
		{
			return s;
		}
		EnsureLoaded();
		bool server = prefix == '/';
		if (!server)
		{
			ChatCommands.EnsureRegistered();
		}
		string serverKey = server ? ServerKey : "";
		List<Candidate> candidates = new List<Candidate>();
		foreach (Entry entry in _entries)
		{
			if (Smart && entry.Server == serverKey && entry.Text.Length > text.Length && entry.Text.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				candidates.Add(new Candidate { Text = entry.Text, Score = Score(entry), Order = 0 });
			}
		}
		int space = text.IndexOf(' ');
		if (space < 0)
		{
			string word = text.Substring(1);
			if (server)
			{
				AddServerCommands(candidates, word, serverKey);
			}
			else
			{
				AddClientCommands(candidates, word);
			}
		}
		else
		{
			int wordStart = text.LastIndexOf(' ') + 1;
			string word = text.Substring(wordStart);
			string before = text.Substring(0, wordStart);
			CommandInfo info = server ? null : Resolve(text.Substring(1, space - 1).ToLowerInvariant());
			if (word.Length > 0)
			{
				int order = 100;
				if (info != null && !string.IsNullOrEmpty(info.Usage))
				{
					foreach (string literal in Literals(info.Usage))
					{
						if (literal.Length > word.Length && literal.StartsWith(word, StringComparison.OrdinalIgnoreCase))
						{
							candidates.Add(new Candidate { Text = before + literal, Word = true, Order = order++ });
						}
					}
				}
				if (server || (info != null && info.Usage.IndexOf("player", StringComparison.OrdinalIgnoreCase) >= 0))
				{
					foreach (string name in PlayerNames(word))
					{
						candidates.Add(new Candidate { Text = before + name, Word = true, Order = order++ });
					}
				}
			}
			if (server)
			{
				AddServerArguments(candidates, s, text, before, word);
			}
			else if (info != null && !string.IsNullOrEmpty(info.Usage) && text.Substring(space).Trim().Length == 0)
			{
				s.Usage = info.Usage;
			}
		}
		candidates.Sort((Candidate a, Candidate b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : (a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Text, b.Text)));
		foreach (Candidate candidate in candidates)
		{
			s.Add(candidate.Text, candidate.Word);
		}
		return s;
	}

	private static bool AddEmojis(Suggestion s, string text)
	{
		int start = text.LastIndexOf(' ') + 1;
		string word = text.Substring(start);
		if (word.Length < 3 || word[0] != ':' || word.IndexOf(':', 1) >= 0)
		{
			return false;
		}
		string code = word.Substring(1);
		List<string> names = new List<string>();
		foreach (string name in ChatEmojis.Items.Keys)
		{
			if (name.StartsWith(code, StringComparison.OrdinalIgnoreCase))
			{
				names.Add(name);
			}
		}
		if (names.Count == 0)
		{
			return false;
		}
		names.Sort((a, b) => a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b));
		string before = text.Substring(0, start);
		foreach (string name in names)
		{
			s.Add(before + ":" + name + ":", word: false);
		}
		return true;
	}

	private static void AddServerCommands(List<Candidate> candidates, string word, string serverKey)
	{
		HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (Entry entry in _entries)
		{
			if (Smart && entry.Text[0] == '/')
			{
				names.Add(Head(entry.Text));
			}
		}
		bool onlyLearned = word.Length == 0;
		EnsureServerTemplates();
		if (!onlyLearned)
		{
			foreach (string name in _serverNames)
			{
				names.Add(name);
			}
		}
		int order = 1000;
		foreach (string name in names)
		{
			if (name.Length <= word.Length || !name.StartsWith(word, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			double score = HeadScore('/', name, serverKey) + 0.5 * HeadScore('/', name, null);
			if (onlyLearned && score <= 0.0)
			{
				continue;
			}
			candidates.Add(new Candidate { Text = "/" + name, Word = true, Score = score + 0.01, Order = order + (_serverNames.IndexOf(name.ToLowerInvariant()) + 1) });
		}
	}

	private static void AddClientCommands(List<Candidate> candidates, string word)
	{
		char specifier = ChatCommands.CommandSpecifier;
		bool onlyLearned = word.Length == 0;
		foreach (CommandInfo info in CommandRegistry.HelpEntries)
		{
			string best = null;
			int bestRank = int.MaxValue;
			for (int i = 0; i < info.Names.Count; i++)
			{
				string name = info.Names[i];
				if (name.Length <= word.Length || !name.StartsWith(word, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				int rank = (i == 0 ? 0 : 1000) + name.Length;
				if (rank < bestRank)
				{
					bestRank = rank;
					best = name;
				}
			}
			if (best == null || IsaClient.Networking.ServerModes.BlocksCommand(best))
			{
				continue;
			}
			double score = 0.0;
			foreach (string name in info.Names)
			{
				score += HeadScore(specifier, name.ToLowerInvariant(), null);
			}
			if (onlyLearned && score <= 0.0)
			{
				continue;
			}
			candidates.Add(new Candidate { Text = specifier + best, Word = true, Score = score > 0.0 ? score + 0.01 : 0.0, Order = 1000 + bestRank });
		}
		if (word.Length == 0)
		{
			return;
		}
		foreach (KeyValuePair<string, string> abbreviation in ChatCommands.CommandAbbreviations)
		{
			if (abbreviation.Key.Length > word.Length && abbreviation.Key.StartsWith(word, StringComparison.OrdinalIgnoreCase))
			{
				double score = HeadScore(specifier, abbreviation.Key.ToLowerInvariant(), null);
				candidates.Add(new Candidate { Text = specifier + abbreviation.Key, Word = true, Score = score > 0.0 ? score + 0.01 : 0.0, Order = 1500 + abbreviation.Key.Length });
			}
		}
	}

	private static IEnumerable<string> PlayerNames(string word)
	{
		string wanted = word.TrimStart('"');
		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player == null || !player.active || string.IsNullOrEmpty(player.name))
			{
				continue;
			}
			string name = player.name;
			if (name.Length > wanted.Length && name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase))
			{
				yield return name.IndexOf(' ') >= 0 ? "\"" + name + "\"" : name;
			}
		}
	}

	private static CommandInfo Resolve(string command)
	{
		CommandInfo info = CommandRegistry.FindHelp(command);
		if (info == null && ChatCommands.CommandAbbreviations.TryGetValue(command, out var target))
		{
			string head = (target ?? "").TrimStart('.', ChatCommands.CommandSpecifier).Split(' ')[0];
			info = CommandRegistry.FindHelp(head);
		}
		return info;
	}

	private static IEnumerable<string> Literals(string usage)
	{
		string flat = usage.Replace('<', '|').Replace('>', '|').Replace('[', '|').Replace(']', '|').Replace('(', '|').Replace(')', '|');
		foreach (string part in flat.Split('|'))
		{
			string trimmed = part.Trim();
			if (trimmed.Length == 0)
			{
				continue;
			}
			string first = trimmed.Split(' ')[0];
			bool word = first.Length > 1;
			foreach (char c in first)
			{
				if (!char.IsLower(c))
				{
					word = false;
					break;
				}
			}
			if (word && !Placeholders.Contains(first))
			{
				yield return first;
			}
		}
	}

	#endregion

	public static bool Tab(bool backwards)
	{
		Suggestion s = Active;
		if (s.Options.Count == 0)
		{
			return false;
		}
		if (s == _cycle)
		{
			_selected = (_selected + (backwards ? s.Options.Count - 1 : 1)) % s.Options.Count;
		}
		Apply(s, _selected, s.Options.Count == 1);
		return true;
	}

	private static void Apply(Suggestion s, int index, bool finish)
	{
		string text = s.Options[index];
		if (finish)
		{
			Main.chatText = s.Words[index] ? text + " " : text;
			_cycle = null;
			_current = null;
		}
		else
		{
			Main.chatText = text;
			_cycle = s;
			_cycleText = text;
			_selected = index;
		}
		SoundEngine.PlaySound(12);
	}

	public static void DrawGhost(SpriteBatch spriteBatch, Vector2 textEnd)
	{
		Suggestion s = Active;
		string ghost = null;
		if (s != _cycle && s.Options.Count > 0)
		{
			string option = s.Options[_selected];
			if (option.Length > s.Text.Length && option.StartsWith(s.Text, StringComparison.OrdinalIgnoreCase))
			{
				ghost = option.Substring(s.Text.Length);
			}
		}
		bool usage = false;
		if (ghost == null && s.Usage != null)
		{
			ghost = s.Usage;
			usage = true;
		}
		if (ghost != null)
		{
			Shadowed(spriteBatch, ghost, textEnd, usage ? UsageColor * 0.75f : GhostColor, 1f);
		}
	}

	private static void Shadowed(SpriteBatch spriteBatch, string text, Vector2 position, Color color, float scale)
	{
		if (text.Length == 0)
		{
			return;
		}
		TextSnippet[] snippets = new TextSnippet[1]
		{
			new TextSnippet(text, color)
		};
		ChatManager.DrawColorCodedStringWithShadow(spriteBatch, FontAssets.MouseText.Value, snippets, position, 0f, Vector2.Zero, new Vector2(scale), out _);
	}
}
