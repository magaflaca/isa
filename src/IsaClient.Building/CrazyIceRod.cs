using System;
using System.Collections.Generic;
using System.Linq;
using IsaClient.Core;
using IsaClient.Languages;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.Map;
using Terraria.ObjectData;

namespace IsaClient.Building;

public static class CrazyIceRod
{
	public sealed class TileKind
	{
		public int Type;

		public int Style;

		public string Name;

		public string Internal;

		public int Item;

		public int Width = 1;

		public int Height = 1;

		public bool Object;

		public string Id => (Style > 0) ? (Type + ":" + Style) : Type.ToString();

		public bool Block => !Object && Main.tileSolid[Type] && !Main.tileFrameImportant[Type];
	}

	private sealed class Placed
	{
		public int X;

		public int Y;

		public uint Time;

		public int Echoes = 1;

		public bool Answered => Echoes <= 0;

		public readonly List<(int X, int Y, Tile Tile)> Cells = new List<(int, int, Tile)>();
	}

	public const int Rod = ItemID.IceRod;

	private const int ServerReach = 31;

	private const int Around = 8;

	[Setting("CrazyIceRod")]
	public static bool Enabled;

	[Setting("CrazyIceRodTile")]
	public static int Tile = TileID.MagicalIceBlock;

	[Setting("CrazyIceRodStyle")]
	public static int Style;

	[Setting("CrazyIceRodReplace")]
	public static bool Replace = true;

	[Setting("CrazyIceRodFast")]
	public static bool Fast = true;

	[Setting("CrazyIceRodPreview")]
	public static bool Preview = true;

	[Setting("CrazyIceRodFavorites")]
	public static string FavoriteTiles = "";

	private static List<TileKind> _kinds;

	private static readonly List<Placed> _sent = new List<Placed>();

	private static Point _from;

	private static Point _to;

	private static int _step;

	private static uint _lastUse;

	private static int _edits;

	private static string _failed;

	private static Point _failedAt;

	private static Point _toldAt;

	private static (Rectangle Area, int Type, uint Time) _direct;

	private static List<(int X, int Y, Tile Tile)> _undo;

	private const uint RefusedFor = 1800;

	private static readonly (int, int) Gems = (583, 0);

	private static readonly Dictionary<(int, int), uint> _refused = new Dictionary<(int, int), uint>();

	private struct Tree
	{
		public int Sapling;

		public int Style;

		public int[] Grounds;
	}

	private static readonly Dictionary<int, Tree> Trees = new Dictionary<int, Tree>
	{
		[5] = new Tree { Sapling = 20, Grounds = new[] { 2, 23, 60, 70, 109, 147, 199, 477, 492, 633, 661, 662 } },
		[72] = new Tree { Sapling = 0, Grounds = new[] { 70 } },
		[323] = new Tree { Sapling = 20, Grounds = new[] { 53, 112, 116, 234 } },
		[583] = new Tree { Sapling = 590, Style = 0, Grounds = new[] { 1 } },
		[584] = new Tree { Sapling = 590, Style = 1, Grounds = new[] { 1 } },
		[585] = new Tree { Sapling = 590, Style = 2, Grounds = new[] { 1 } },
		[586] = new Tree { Sapling = 590, Style = 3, Grounds = new[] { 1 } },
		[587] = new Tree { Sapling = 590, Style = 4, Grounds = new[] { 1 } },
		[588] = new Tree { Sapling = 590, Style = 5, Grounds = new[] { 1 } },
		[589] = new Tree { Sapling = 590, Style = 6, Grounds = new[] { 1 } },
		[596] = new Tree { Sapling = 595, Grounds = new[] { 2, 23, 109, 199 } },
		[616] = new Tree { Sapling = 615, Grounds = new[] { 2, 23, 109, 199 } },
		[634] = new Tree { Sapling = 20, Grounds = new[] { 633 } }
	};

	private static readonly Dictionary<int, int> Below = new Dictionary<int, int>
	{
		[3] = 2, [73] = 2, [24] = 23, [61] = 60, [74] = 60, [71] = 70, [110] = 109, [113] = 109, [201] = 199, [637] = 633,
		[20] = 2, [27] = 2, [254] = 2, [595] = 2, [615] = 2, [233] = 60, [236] = 60, [238] = 60, [702] = 60, [703] = 60
	};

	private static readonly Dictionary<int, int> Above = new Dictionary<int, int>
	{
		[52] = 2, [382] = 2, [62] = 60, [115] = 109, [205] = 199, [528] = 70, [636] = 23, [638] = 633
	};

	private static readonly Dictionary<int, int> Mowed = new Dictionary<int, int> { [477] = 2, [492] = 109 };

	private static readonly Dictionary<int, int> FirstFrame = new Dictionary<int, int> { [3] = 6, [110] = 4, [113] = 2, [74] = 9, [637] = 6 };

	private static readonly HashSet<int> WithEntity = new HashSet<int> { 378, 395, 423, 470, 471, 475, 520, 597, 698 };

	public static List<TileKind> Kinds => _kinds ??= MakeKinds();

	private static Dictionary<int, List<TileKind>> _styles;

	private static TileKind _current;

	private static int _held;

	private static bool _holding;

	private static int _directStyle;

	public static TileKind Current
	{
		get
		{
			int type = Utils.Clamp(Tile, 0, Kinds.Count - 1);
			int style = Math.Max(0, Style);
			if (_current == null || _current.Type != type || _current.Style != style)
			{
				_current = KindOf(type, style);
			}
			return _current;
		}
	}

	public static TileKind KindOf(int type, int style)
	{
		return StylesOf(type).Find(k => k.Style == style) ?? ((style == 0) ? Kinds[type] : Variant(type, style, 0));
	}

	public static IEnumerable<TileKind> WithoutItem()
	{
		return Kinds.Where(k => k.Item == 0).Append(KindOf(TileID.ClosedDoor, 11));
	}

	public static List<TileKind> StylesOf(int type)
	{
		if (_styles == null)
		{
			_styles = new Dictionary<int, List<TileKind>>();
			foreach (Item item in ContentSamples.ItemsByType.Values.Where(i => i.createTile >= 0 && i.placeStyle >= 0).OrderBy(i => i.placeStyle).ThenBy(i => i.type))
			{
				if (!_styles.TryGetValue(item.createTile, out List<TileKind> list))
				{
					list = new List<TileKind>();
					_styles[item.createTile] = list;
				}
				if (list.Count == 0 || list[list.Count - 1].Style != item.placeStyle)
				{
					list.Add(Variant(item.createTile, item.placeStyle, item.type));
				}
			}
		}
		return _styles.TryGetValue(type, out List<TileKind> found) ? found : new List<TileKind>();
	}

	private static readonly Dictionary<int, List<TileKind>> _allStyles = new Dictionary<int, List<TileKind>>();

	public static List<TileKind> AllStyles(int type)
	{
		if (_allStyles.TryGetValue(type, out List<TileKind> all))
		{
			return all;
		}
		all = new List<TileKind>(StylesOf(type));
		for (int style = 0; style < 256 && Kinds[type].Object; style++)
		{
			if (!all.Exists(k => k.Style == style) && HasPicture(Kinds[type], style))
			{
				all.Add(Variant(type, style, 0));
			}
		}
		all.Sort((a, b) => a.Style.CompareTo(b.Style));
		_allStyles[type] = all;
		return all;
	}

	private static bool HasPicture(TileKind kind, int style)
	{
		if (!kind.Object)
		{
			return false;
		}
		try
		{
			Main.instance.LoadTiles(kind.Type);
			Texture2D texture = TextureAssets.Tile[kind.Type].Value;
			TileObjectData data = TileObjectData.GetTileData(kind.Type, style);
			Point at = FrameOf(kind.Type, data, style);
			Rectangle area = new Rectangle(at.X, at.Y, (data != null) ? (data.CoordinateFullWidth - data.CoordinatePadding) : (kind.Width * 18 - 2), (data != null) ? (data.CoordinateFullHeight - data.CoordinatePadding) : (kind.Height * 18 - 2));
			if (area.Width <= 0 || area.Height <= 0 || area.Right > texture.Width || area.Bottom > texture.Height)
			{
				return false;
			}
			Color[] pixels = new Color[area.Width * area.Height];
			texture.GetData(0, area, pixels, 0, pixels.Length);
			return pixels.Any(c => c.A > 0);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static Point FrameOf(int type, TileObjectData data, int style)
	{
		if (style <= 0)
		{
			return Point.Zero;
		}
		if (data == null)
		{
			return new Point(style * Kinds[type].Width * 18, 0);
		}
		int placement = data.CalculatePlacementStyle(style, 0, 0);
		int line = 0;
		if (data.StyleWrapLimit > 0)
		{
			line = placement / data.StyleWrapLimit * data.StyleLineSkip;
			placement %= data.StyleWrapLimit;
		}
		return new Point(data.CoordinateFullWidth * (data.StyleHorizontal ? placement : line), data.CoordinateFullHeight * (data.StyleHorizontal ? line : placement));
	}

	private static TileKind Variant(int type, int style, int item)
	{
		TileKind kind = Kinds[type];
		TileObjectData data = null;
		if (kind.Object)
		{
			try
			{
				data = TileObjectData.GetTileData(type, style);
			}
			catch (Exception)
			{
			}
		}
		return new TileKind { Type = type, Style = style, Item = item, Name = (item > 0) ? Lang.GetItemNameValue(item) : ((type == TileID.ClosedDoor && style == 11) ? L10n.T("Locked Lihzahrd Door") : (Spaced(kind.Internal) + " " + style)), Internal = kind.Internal, Object = kind.Object, Width = data?.Width ?? kind.Width, Height = data?.Height ?? kind.Height };
	}

	private static List<TileKind> MakeKinds()
	{
		Dictionary<int, int> placers = new Dictionary<int, int>();
		foreach (Item item in ContentSamples.ItemsByType.Values.Where(i => i.createTile >= 0).OrderBy(i => i.placeStyle).ThenBy(i => i.type))
		{
			if (!placers.ContainsKey(item.createTile))
			{
				placers[item.createTile] = item.type;
			}
		}
		List<TileKind> kinds = new List<TileKind>();
		for (int type = 0; type < TileID.Count; type++)
		{
			placers.TryGetValue(type, out int item);
			string internalName = TileID.Search.TryGetName(type, out string n) ? n : ("Tile" + type);
			string name = (item > 0) ? Lang.GetItemNameValue(item) : MapName(type);
			name = string.IsNullOrWhiteSpace(name) ? Spaced(internalName) : name;
			TileKind kind = new TileKind { Type = type, Name = name, Internal = internalName, Item = item, Object = Main.tileFrameImportant[type] };
			TileObjectData data = kind.Object ? TileObjectData.GetTileData(type, 0) : null;
			if (data != null)
			{
				kind.Width = data.Width;
				kind.Height = data.Height;
			}
			else if (WidthOf(type) > 1)
			{
				kind.Width = WidthOf(type);
				kind.Height = 2;
			}
			kinds.Add(kind);
		}
		return kinds;
	}

	private static string MapName(int type)
	{
		return (MapHelper.tileOptionCounts[type] > 0) ? Lang.GetMapObjectName(MapHelper.TileToLookup(type, 0)) : "";
	}

	private static string Spaced(string name)
	{
		System.Text.StringBuilder text = new System.Text.StringBuilder();
		for (int i = 0; i < name.Length; i++)
		{
			if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
			{
				text.Append(' ');
			}
			text.Append(name[i]);
		}
		return text.ToString();
	}

	public static List<TileKind> Find(string query)
	{
		string q = (query ?? "").Trim().TrimStart('#');
		if (q.Length == 0)
		{
			return Kinds.ToList();
		}
		if (int.TryParse(q, out int id))
		{
			return Kinds.Where(k => k.Type.ToString().StartsWith(q, StringComparison.Ordinal)).OrderBy(k => k.Type != id).ThenBy(k => k.Type).ToList();
		}
		string[] words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
		bool Has(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
		bool Is(TileKind k) => string.Equals(k.Name, q, StringComparison.OrdinalIgnoreCase) || string.Equals(k.Internal, q.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
		return Kinds.Concat(Kinds.SelectMany(k => StylesOf(k.Type)).Where(k => k.Style > 0 && words.All(w => Has(k.Name, w)))).Where(k => words.All(w => Has(k.Name, w) || Has(k.Internal, w)))
			.OrderBy(k => !Is(k))
			.ThenBy(k => !k.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
			.ThenBy(k => k.Name.Length)
			.ToList();
	}

	public static void Pick(TileKind kind)
	{
		Tile = kind.Type;
		Style = kind.Style;
		ClientSettings.Save();
	}

	public static void SetEnabled(bool on)
	{
		Enabled = on;
		ClientSettings.Save();
	}

	public static HashSet<int> Favorites()
	{
		HashSet<int> set = new HashSet<int>();
		foreach (string part in (FavoriteTiles ?? "").Split(','))
		{
			if (int.TryParse(part, out int type) && type >= 0 && type < TileID.Count)
			{
				set.Add(type);
			}
		}
		return set;
	}

	public static void ToggleFavorite(int type)
	{
		HashSet<int> set = Favorites();
		if (!set.Remove(type))
		{
			set.Add(type);
		}
		FavoriteTiles = string.Join(",", set.OrderBy(t => t));
		ClientSettings.Save();
	}

	public static bool Holding(Player player)
	{
		return player.HeldItem.type == Rod || CrazyRod.Is(player.HeldItem);
	}

	private static bool Active(Item item)
	{
		return (Enabled && item.type == Rod) || (CrazyRod.Is(item) && !ServerModes.CheatsBlocked);
	}

	public static bool Handles(Player player, Item item)
	{
		return Active(item) && item.createTile < 0 && player.whoAmI == Main.myPlayer && !Main.gameMenu && !IsaClient.Items.ShotPreview.Busy;
	}

	#region Placing

	public static void Use(Player player, Item item)
	{
		if (player.noBuilding)
		{
			return;
		}
		Point target = new Point(Player.tileTargetX, Player.tileTargetY);
		if (Main.GameUpdateCount - _lastUse >= 20 || !Current.Block)
		{
			_from = target;
			_to = target;
			_step = 0;
		}
		else if (target != _to)
		{
			_from = Along(_from, _to, _step);
			_to = target;
			_step = 1;
		}
		_lastUse = Main.GameUpdateCount;
		_edits = 0;
		int steps = Math.Max(Math.Abs(_to.X - _from.X), Math.Abs(_to.Y - _from.Y));
		for (_step = Math.Min(_step, steps); ; _step++)
		{
			Point cell = Along(_from, _to, _step);
			if (Place(player, Current.Type, cell.X, cell.Y, Current.Style))
			{
				player.SetItemTime(Math.Max(Fast ? 3 : item.useTime, _edits * 3));
				if (CrazyRod.Is(item))
				{
					CrazyRod.Sparkle(cell.X, cell.Y);
				}
				return;
			}
			if (_step >= steps)
			{
				return;
			}
		}
	}

	private static Point Along(Point from, Point to, int step)
	{
		int steps = Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y));
		if (steps == 0 || step >= steps)
		{
			return to;
		}
		return new Point(from.X + (int)Math.Round((to.X - from.X) * (double)step / steps), from.Y + (int)Math.Round((to.Y - from.Y) * (double)step / steps));
	}

	public static bool InReach(Player player, int x, int y)
	{
		if (!WorldGen.InWorld(x, y, Around + 4))
		{
			return false;
		}
		if (Main.netMode != 1 || !ServerDetection.OnTshockServer)
		{
			return true;
		}
		return Math.Abs((int)(player.position.X / 16f) - x) <= ServerReach && Math.Abs((int)(player.position.Y / 16f) - y) <= ServerReach;
	}

	private static bool Swaps(int type, int x, int y)
	{
		return WorldGen.WouldTileReplacementWork(type, x, y) && WorldGen.IsTileReplaceable(x, y);
	}

	private static bool OnTShock => Main.netMode == 1 && ServerDetection.OnTshockServer;

	private static bool OnlySwaps(int type)
	{
		return OnTShock && Kinds[type].Item == 0;
	}

	private static bool Yields(int type)
	{
		return Main.tileCut[type] || TileID.Sets.BreakableWhenPlacing[type];
	}

	private static int SoilOf(int type)
	{
		switch (type)
		{
		case 2:
		case 23:
		case 109:
		case 199:
			return 0;
		case 60:
		case 70:
		case 661:
		case 662:
			return 59;
		case 633:
			return 57;
		default:
			return Main.tileMoss[type] ? 1 : -1;
		}
	}

	private static bool GrowsOn(int type, int ground)
	{
		return ground == SoilOf(type) || (ground == 38 && Main.tileMoss[type]) || (ground == 59 && (type == 23 || type == 199));
	}

	private static int StyleAt(Tile tile)
	{
		if (TileID.Sets.Platforms[tile.type])
		{
			return tile.frameY / 18;
		}
		if (TileID.Sets.Torches[tile.type])
		{
			return tile.frameY / 22;
		}
		if (TileID.Sets.BasicChest[tile.type])
		{
			return tile.frameX / 36;
		}
		return (TileID.Sets.BasicDresser[tile.type] || TileID.Sets.Campfires[tile.type]) ? (tile.frameX / 54) : -1;
	}

	public static TileKind KindAt(int x, int y)
	{
		Tile tile = Framing.GetTileSafely(x, y);
		int type = tile.type;
		int style = 0;
		switch (type)
		{
		case TileID.OpenDoor:
			type = TileID.ClosedDoor;
			style = tile.frameY / 54 + tile.frameX / 72 * 36;
			break;
		case TileID.TrapdoorOpen:
			type = TileID.TrapdoorClosed;
			break;
		case TileID.TallGateOpen:
			type = TileID.TallGateClosed;
			break;
		case TileID.MatureHerbs:
		case TileID.BloomingHerbs:
			type = TileID.ImmatureHerbs;
			style = tile.frameX / 18;
			break;
		default:
			style = Trees.ContainsKey(type) ? 0 : StyleAt(tile);
			if (style < 0)
			{
				style = StyleFromFrame(tile);
			}
			break;
		}
		if (!StylesOf(type).Exists(k => k.Style == style) && (style < 0 || style > 255 || OnlyTurns(type) || !HasPicture(Kinds[type], style)))
		{
			style = 0;
		}
		return KindOf(type, style);
	}

	private static bool OnlyTurns(int type)
	{
		TileObjectData data = Kinds[type].Object ? TileObjectData.GetTileData(type, 0) : null;
		return data != null && data.AlternatesCount > 0 && data.StyleMultiplier <= 1 && StylesOf(type).Count == 1;
	}

	private static int StyleFromFrame(Tile tile)
	{
		TileKind kind = Kinds[tile.type];
		if (!kind.Object)
		{
			return 0;
		}
		TileObjectData data = TileObjectData.GetTileData(tile.type, 0);
		if (data == null)
		{
			return tile.frameX / (kind.Width * 18);
		}
		int column = tile.frameX / data.CoordinateFullWidth;
		int row = tile.frameY / data.CoordinateFullHeight;
		int placement = data.StyleHorizontal ? column : row;
		int line = (data.StyleHorizontal ? row : column) / Math.Max(1, data.StyleLineSkip);
		return (line * data.StyleWrapLimit + placement) / Math.Max(1, data.StyleMultiplier);
	}

	private static int LastStyle(int type)
	{
		switch (type)
		{
		case TileID.Presents:
			return 6;
		case TileID.Explosives:
			return 1;
		case TileID.Crystals:
			return 17;
		case TileID.MinecartTrack:
			return 3;
		default:
			return (StylesOf(type).Count == 0) ? -1 : StylesOf(type).Max(k => k.Style);
		}
	}

	public static bool ServerRefuses(TileKind kind)
	{
		return OnTShock && (IsRefused(Key(kind.Type, kind.Style)) || (Kinds[kind.Type].Item > 0 && kind.Style > LastStyle(kind.Type) && !Fits4(kind)));
	}

	private static bool Fits4(TileKind kind)
	{
		return kind.Width <= 4 && kind.Height <= 4;
	}

	private static (int, int) Key(int type, int style)
	{
		return (type, (Kinds[type].Item == 0) ? 0 : style);
	}

	private static bool IsRefused((int, int) key)
	{
		return _refused.TryGetValue(key, out uint time) && Main.GameUpdateCount - time < RefusedFor;
	}

	private static bool IsGem(int type)
	{
		return type >= 583 && type <= 589;
	}

	private static string Blocked(Player player, int type, int x, int y, int style = 0)
	{
		if (!InReach(player, x, y))
		{
			return "Too far";
		}
		Tile tile = Framing.GetTileSafely(x, y);
		bool free = !tile.active() || Yields(tile.type);
		if (tile.active() && tile.type == type)
		{
			int there = StyleAt(tile);
			return (Replace && there >= 0 && there != style && Swaps(type, x, y)) ? null : "Already there";
		}
		bool beyond = OnTShock && Kinds[type].Item > 0 && style > LastStyle(type);
		if (beyond && (IsRefused(Key(type, style)) || !Fits4(Variant(type, style, 0))))
		{
			return "This server doesn't let you place it";
		}
		if (Trees.TryGetValue(type, out Tree tree))
		{
			if (!free)
			{
				return "Point at the empty spot above the ground";
			}
			if (OnTShock && IsGem(type) && y <= Main.worldSurface && IsRefused(Gems))
			{
				return "Here it only grows underground";
			}
			if (OnTShock && !IsGem(type) && IsRefused(Key(type, 0)))
			{
				return "This server doesn't let you place it";
			}
			return (type == 323 && !Fits(tree.Grounds, x, y + 1)) ? "It grows on sand" : null;
		}
		if (Mowed.TryGetValue(type, out int grass))
		{
			return (tile.active() && tile.type == grass) ? null : Blocked(player, grass, x, y);
		}
		int soil = SoilOf(type);
		if (soil >= 0)
		{
			if (tile.active() && GrowsOn(type, tile.type))
			{
				return null;
			}
			return Blocked(player, soil, x, y);
		}
		if (OnlySwaps(type))
		{
			if (Kinds[type].Block)
			{
				if (!tile.active() || Main.tileCut[tile.type])
				{
					return (TileID.Sets.Conversion.Grass[type]) ? "It only grows by itself" : (Collision.EmptyTile(x, y, ignoreTiles: true) ? null : "Something is in the way");
				}
				return (Replace && Swaps(type, x, y)) ? null : "Something is in the way";
			}
			if (IsRefused(Key(type, 0)))
			{
				return "This server doesn't let you place it";
			}
			if (!free)
			{
				return "Something is in the way";
			}
			return (Below.ContainsKey(type) && !HasGround(type, x, y)) ? Ground(Below[type]) : ((Above.ContainsKey(type) && !HasCeiling(type, x, y)) ? "It hangs from grass" : null);
		}
		if (!tile.active())
		{
			return (!Main.tileSolid[type] || Main.tileSolidTop[type] || Collision.EmptyTile(x, y)) ? null : "Something is in the way";
		}
		if (free)
		{
			return null;
		}
		return (Replace && (Swaps(type, x, y) || (!Main.tileFrameImportant[tile.type] && !Main.tileFrameImportant[type] && !Supports(x, y)))) ? null : "Something is in the way";
	}

	private static string Ground(int grass)
	{
		return grass switch
		{
			60 => "It grows on jungle grass",
			70 => "It grows on mushroom grass",
			633 => "It grows on ash grass",
			_ => "It grows on grass"
		};
	}

	private static bool Fits(int[] grounds, int x, int y)
	{
		Tile tile = Framing.GetTileSafely(x, y);
		return tile.nactive() && !tile.halfBrick() && tile.slope() == 0 && Array.IndexOf(grounds, tile.type) >= 0;
	}

	private static bool HasGround(int type, int x, int y)
	{
		int[] ground = { Below[type] };
		return Fits(ground, x, y + 1) && (WidthOf(type) < 2 || Fits(ground, x + 1, y + 1));
	}

	private static bool Mow(Player player, int type, int grass, int x, int y)
	{
		Tile tile = Main.tile[x, y];
		if (!(tile.active() && tile.type == grass) && !Place(player, grass, x, y))
		{
			return false;
		}
		if (TileID.Sets.IsVine[Framing.GetTileSafely(x, y + 1).type] && Framing.GetTileSafely(x, y + 1).active())
		{
			_failed = "Something is in the way";
			return false;
		}
		tile.type = (ushort)type;
		WorldGen.SquareTileFrame(x, y);
		if (Main.netMode == 1)
		{
			_sent.RemoveAll(p => p.X == x && p.Y == y && p.Answered);
			foreach (Placed placed in _sent)
			{
				for (int i = 0; i < placed.Cells.Count; i++)
				{
					if (placed.Cells[i].X == x && placed.Cells[i].Y == y)
					{
						placed.Cells[i].Tile.CopyFrom(tile);
					}
				}
			}
			NetMessage.SendTileSquare(-1, x, y, 1, 1);
			_edits++;
		}
		return true;
	}

	private static bool HasCeiling(int type, int x, int y)
	{
		Tile above = Framing.GetTileSafely(x, y - 1);
		return above.active() && (above.type == Above[type] || above.type == type);
	}

	private static int WidthOf(int type)
	{
		return (type == 238 || type == 236 || type == 702) ? 2 : ((type == 233) ? 3 : ((type == 27 || type == 254) ? 2 : 1));
	}

	private static bool Supports(int x, int y)
	{
		Tile above = Framing.GetTileSafely(x, y - 1);
		return above.active() && (TileID.Sets.BasicChest[above.type] || TileID.Sets.BasicDresser[above.type] || TileID.Sets.PreventsTileReplaceIfOnTopOfIt[above.type]);
	}

	public static bool Place(Player player, int type, int x, int y, int style = 0)
	{
		_failed = Blocked(player, type, x, y, style);
		_failedAt = new Point(x, y);
		if (_failed != null)
		{
			return false;
		}
		if (Trees.TryGetValue(type, out Tree tree))
		{
			return Grow(player, type, tree, x, y);
		}
		Tile tile = Main.tile[x, y];
		if (Mowed.TryGetValue(type, out int grass))
		{
			return Mow(player, type, grass, x, y);
		}
		int soil = SoilOf(type);
		if (soil >= 0 && !(tile.active() && GrowsOn(type, tile.type)))
		{
			return Put(player, soil, x, y) && Put(player, type, x, y);
		}
		bool planted = Kinds[type].Item > 0;
		if (Below.TryGetValue(type, out int ground) && (planted || !OnTShock))
		{
			for (int i = 0; i < WidthOf(type); i++)
			{
				if (!Lay(player, ground, x + i, y + 1))
				{
					_failed = Ground(ground);
					return false;
				}
			}
			if (planted && PutStyle(player, type, x, y, style))
			{
				return true;
			}
			_failed = "There is no room for it";
			return !planted && Stamp(type, x, y, style);
		}
		if (Above.TryGetValue(type, out int ceiling) && !OnTShock)
		{
			if (!HasCeiling(type, x, y) && !Lay(player, ceiling, x, y - 1))
			{
				_failed = "It hangs from grass";
				return false;
			}
			return Stamp(type, x, y, style);
		}
		if (!Kinds[type].Block && (OnlySwaps(type) || (OnTShock && style > LastStyle(type)) || (Kinds[type].Item == 0 && style > 0)))
		{
			return Stamp(type, x, y, style);
		}
		if (PutStyle(player, type, x, y, style))
		{
			return true;
		}
		if (!OnTShock && !Kinds[type].Block && Kinds[type].Item == 0 && !tile.active() && Stamp(type, x, y, style))
		{
			return true;
		}
		_failed = "It needs its floor, wall, ceiling or table";
		return false;
	}

	public static bool PlaceForItem(Player player, int type, int style, int x, int y)
	{
		Item item = player.HeldItem;
		if (player.whoAmI != Main.myPlayer || Kinds[type].Item > 0 || item.createTile != type || ContentSamples.ItemsByType[item.type].createTile == type || (OnTShock && (!Kinds[type].Object || Trees.ContainsKey(type))))
		{
			return false;
		}
		_failed = null;
		bool placed = OnTShock ? (!IsRefused(Key(type, style)) && Stamp(type, x, y, style)) : Place(player, type, x, y, style);
		if (placed)
		{
			player.ApplyItemTime(item, player.tileSpeed);
		}
		else if (_failed != null && _toldAt != new Point(x, y))
		{
			_toldAt = new Point(x, y);
			CombatText.NewText(new Rectangle(x * 16, y * 16, 16, 16), new Color(255, 170, 170), L10n.T(_failed));
		}
		return true;
	}

	private static bool Lay(Player player, int ground, int x, int y)
	{
		if (Fits(new[] { ground }, x, y))
		{
			return true;
		}
		Tile tile = Framing.GetTileSafely(x, y);
		if (tile.active() && !Yields(tile.type) && !GrowsOn(ground, tile.type))
		{
			return false;
		}
		int soil = SoilOf(ground);
		if (soil >= 0 && !(tile.active() && GrowsOn(ground, tile.type)) && !Put(player, soil, x, y))
		{
			return false;
		}
		return Put(player, ground, x, y);
	}

	private static bool Grow(Player player, int type, Tree tree, int x, int y)
	{
		int ground = tree.Grounds[0];
		for (int i = -1; i <= 1; i++)
		{
			if (!Fits(tree.Grounds, x + i, y + 1) && (type == 323 || !Lay(player, ground, x + i, y + 1)))
			{
				if (i == 0)
				{
					_failed = "The ground here doesn't fit this tree";
					return false;
				}
			}
		}
		if (OnTShock && tree.Sapling > 0 && (!IsGem(type) || y > Main.worldSurface))
		{
			if (!((type == 5) ? Put(player, tree.Sapling, x, y) : PutObject(player, tree.Sapling, x, y, tree.Style)))
			{
				_failed = "There is no room for it";
				return false;
			}
			Projectile.NewProjectile(player.GetProjectileSource_Item(player.HeldItem), new Vector2(x * 16 + 8, y * 16 + 8), new Vector2(0f, -1.5f), ProjectileID.Fertilizer, 0, 0f, player.whoAmI);
			_edits += 3;
			return true;
		}
		Rectangle area = new Rectangle(x - 6, y - 40, 13, 42);
		if (!WorldGen.InWorld(area.X, area.Y, 5))
		{
			_failed = "There is no room for it";
			return false;
		}
		List<(int X, int Y, Tile Tile)> before = new List<(int, int, Tile)>();
		for (int i = area.X; i < area.Right; i++)
		{
			for (int j = area.Y; j <= y; j++)
			{
				Tile copy = new Tile();
				copy.CopyFrom(Framing.GetTileSafely(i, j));
				before.Add((i, j, copy));
			}
		}
		if (Main.tile[x, y].active())
		{
			WorldGen.KillTile(x, y, noItem: true);
		}
		bool grown = (type == 72) ? WorldGen.GrowShroom(x, y + 1) : WorldGen.TryGrowingTreeByType(type, x, y + 1, 0, ignoreWalls: true);
		if (!grown)
		{
			_failed = "There is no room for it";
			return false;
		}
		WorldGen.TreeGrowFXCheck(x, y);
		if (Main.netMode == 1)
		{
			_direct = (new Rectangle(x - 1, y - 3, 3, 4), type, Main.GameUpdateCount);
			_undo = before;
			_directStyle = 0;
			Placed tall = new Placed { X = x, Y = y, Time = Main.GameUpdateCount };
			foreach ((int X, int Y, Tile Tile) cell in before)
			{
				if (Main.tile[cell.X, cell.Y].active() && !cell.Tile.active())
				{
					Tile copy = new Tile();
					copy.CopyFrom(Main.tile[cell.X, cell.Y]);
					tall.Cells.Add((cell.X, cell.Y, copy));
				}
			}
			_sent.Add(tall);
			int highest = tall.Cells.Min(c => c.Y);
			for (int top = y - 3; ; top -= 3)
			{
				NetMessage.SendTileSquare(-1, x - 1, top, 3, 4);
				if (top <= highest)
				{
					break;
				}
			}
		}
		_edits += 5;
		return true;
	}

	private static bool Stamp(int type, int x, int y, int style)
	{
		TileKind kind = Kinds[type];
		TileObjectData data = TileObjectData.GetTileData(type, style);
		int width = Math.Max(kind.Width, WidthOf(type));
		int height = (WidthOf(type) > 1) ? 2 : kind.Height;
		int left = x - ((data != null) ? data.Origin.X : 0);
		int top = (data != null) ? (y - data.Origin.Y) : (y - height + 1);
		for (int i = left; i < left + width; i++)
		{
			for (int j = top; j < top + height; j++)
			{
				Tile there = Framing.GetTileSafely(i, j);
				if (there.active() && !Yields(there.type))
				{
					_failed = "There is no room for it";
					return false;
				}
			}
		}
		Tile[,] before = Copy(x, y);
		Point start = FrameOf(type, data, style);
		int frameY = start.Y;
		for (int j = 0; j < height; j++)
		{
			for (int i = 0; i < width; i++)
			{
				Tile tile = Main.tile[left + i, top + j];
				tile.active(active: true);
				tile.type = (ushort)type;
				tile.halfBrick(halfBrick: false);
				tile.slope(0);
				tile.ClearBlockPaintAndCoating();
				tile.frameX = (short)(start.X + ((style == 0 && FirstFrame.TryGetValue(type, out int first)) ? first : i) * ((data != null) ? (data.CoordinateWidth + data.CoordinatePadding) : 18));
				tile.frameY = (short)frameY;
			}
			frameY += ((data != null && j < data.CoordinateHeights.Length) ? data.CoordinateHeights[j] : 16) + 2;
		}
		for (int i = left; i < left + width; i++)
		{
			for (int j = top; j < top + height; j++)
			{
				WorldGen.TileFrame(i, j);
			}
		}
		for (int i = left; i < left + width; i++)
		{
			for (int j = top; j < top + height; j++)
			{
				if (!Main.tile[i, j].active() || Main.tile[i, j].type != type)
				{
					Restore(before, x, y);
					_failed = "It doesn't hold here";
					return false;
				}
			}
		}
		Terraria.Audio.SoundEngine.PlaySound(0, x * 16, y * 16);
		if (Main.netMode == 1)
		{
			_direct = (new Rectangle(left, top, width, height), type, Main.GameUpdateCount);
			_undo = null;
			_directStyle = style;
			NetMessage.SendTileSquare(-1, left, top, width, height);
			Track(x, y, Changed(before, x, y, type), 0);
			_edits += 5;
		}
		return true;
	}

	private static bool PutStyle(Player player, int type, int x, int y, int style)
	{
		if (!OnTShock)
		{
			return Put(player, type, x, y, style);
		}
		if (style == 0 && Put(player, type, x, y))
		{
			return true;
		}
		int item = StylesOf(type).Find(k => k.Style == style)?.Item ?? 0;
		if (item == 0 && style == 0)
		{
			return false;
		}
		return PutHeld(player, type, x, y, style, (item > 0) ? item : ItemID.StaffofRegrowth);
	}

	private static bool PutHeld(Player player, int type, int x, int y, int style, int item)
	{
		_held = item;
		try
		{
			return Put(player, type, x, y, style);
		}
		finally
		{
			_held = 0;
			if (_holding)
			{
				_holding = false;
				NetMessage.SendData(13, -1, -1, null, player.whoAmI);
				NetMessage.SendData(5, -1, -1, null, player.whoAmI, PlayerItemSlotID.InventoryMouseItem, player.inventory[PlayerItemSlotID.InventoryMouseItem].prefix);
			}
		}
	}

	private static bool PutObject(Player player, int type, int x, int y, int style)
	{
		return PutHeld(player, type, x, y, style, StylesOf(type).Find(k => k.Style == style)?.Item ?? 0);
	}

	private static void Hold(Player player)
	{
		if (_held > 0 && !_holding)
		{
			_holding = true;
			IsaClient.Movement.TeleportTools.FakeNetMessage13(player.position, PlayerItemSlotID.InventoryMouseItem);
			RawPackets.SendModifiedData(5, -1, -1, null, player.whoAmI, PlayerItemSlotID.InventoryMouseItem, 0f, _held);
		}
	}

	private static bool HoldsItem => _held > 0 && _held != ItemID.StaffofRegrowth;

	private static bool Put(Player player, int type, int x, int y, int style = 0)
	{
		Tile[,] before = Copy(x, y);
		Tile tile = Main.tile[x, y];
		bool occupied = tile.active();
		bool online = Main.netMode == 1;
		int action = 1;
		if (OnlySwaps(type) && (!occupied || Main.tileCut[tile.type]))
		{
			WorldGen.PlaceTile(x, y, TileID.MagicalIceBlock, mute: true, forced: occupied, player.whoAmI);
			if (!WorldGen.ReplaceTile(x, y, type, 0))
			{
				Restore(before, x, y);
				return false;
			}
			NetMessage.SendData(17, -1, -1, null, 1, x, y, TileID.MagicalIceBlock);
			_edits++;
			action = 21;
		}
		else if (TileID.Sets.BasicChest[type] || TileID.Sets.BasicDresser[type])
		{
			if (occupied && Swaps(type, x, y))
			{
				action = 21;
				WorldGen.ReplaceTile(x, y, type, style);
			}
			else
			{
				if (!TileObject.CanPlace(x, y, type, style, player.direction, out TileObject chest))
				{
					return false;
				}
				if (OnTShock && _held == ItemID.StaffofRegrowth)
				{
					TileObject.Place(chest);
					Hold(player);
					NetMessage.SendData(17, -1, -1, null, 1, x, y, type, style);
					_edits += 2;
					Track(x, y, Changed(before, x, y, type), 2);
					return true;
				}
				Hold(player);
				WorldGen.PlaceTile(x, y, type, mute: false, forced: false, player.whoAmI, style);
				List<(int X, int Y, Tile Tile)> box = Changed(before, x, y, type);
				Track(x, y, box, 0);
				return box.Count > 0;
			}
		}
		else if (TileObjectData.CustomPlace(type, style) && type != 82 && type != 227 && type != 4 && (!OnTShock || WithEntity.Contains(type) || HoldsItem))
		{
			if (!PlaceObject(player, type, x, y, style))
			{
				return false;
			}
			Track(x, y, Changed(before, x, y, type), 0);
			return true;
		}
		else if (occupied && !Yields(tile.type) && !GrowsOn(type, tile.type) && Swaps(type, x, y))
		{
			action = 21;
			WorldGen.ReplaceTile(x, y, type, style);
		}
		else
		{
			WorldGen.PlaceTile(x, y, type, mute: false, forced: occupied, player.whoAmI, style);
			WorldGen.SquareTileFrame(x, y);
		}
		List<(int X, int Y, Tile Tile)> cells = Changed(before, x, y, type);
		if (cells.Count == 0)
		{
			Restore(before, x, y);
			return false;
		}
		if (online)
		{
			int sent = (OnTShock && action == 1) ? ((type == 661) ? 23 : ((type == 662) ? 199 : type)) : type;
			Hold(player);
			NetMessage.SendData(17, -1, -1, null, action, x, y, sent, style);
			_edits++;
			if (type != TileID.MagicalIceBlock)
			{
				Track(x, y, cells, HoldsItem ? 0 : ((_held > 0) ? 2 : 1));
			}
		}
		return true;
	}

	private static void Track(int x, int y, List<(int X, int Y, Tile Tile)> cells, int echoes)
	{
		if (Main.netMode != 1 || cells.Count == 0)
		{
			return;
		}
		Placed placed = new Placed { X = x, Y = y, Time = Main.GameUpdateCount, Echoes = echoes };
		placed.Cells.AddRange(cells);
		_sent.Add(placed);
	}

	private static bool PlaceObject(Player player, int type, int x, int y, int style)
	{
		if (!TileObject.CanPlace(x, y, (ushort)type, style, player.direction, out TileObject data) || !TileObject.Place(data))
		{
			return false;
		}
		WorldGen.SquareTileFrame(x, y);
		Terraria.Audio.SoundEngine.PlaySound(0, x * 16, y * 16);
		TileObjectData.CallPostPlacementPlayerHook(x, y, type, style, player.direction, data.alternate, data);
		_edits++;
		if (Main.netMode == 1 && (!OnTShock || (HoldsItem && !WithEntity.Contains(type))))
		{
			Hold(player);
			NetMessage.SendObjectPlacement(-1, x, y, data.type, data.style, data.alternate, data.random, player.direction);
		}
		return true;
	}

	private static Tile[,] Copy(int x, int y)
	{
		Tile[,] copy = new Tile[Around * 2 + 1, Around * 2 + 1];
		for (int i = -Around; i <= Around; i++)
		{
			for (int j = -Around; j <= Around; j++)
			{
				Tile tile = new Tile();
				tile.CopyFrom(Framing.GetTileSafely(x + i, y + j));
				copy[i + Around, j + Around] = tile;
			}
		}
		return copy;
	}

	private static void Restore(Tile[,] copy, int x, int y)
	{
		for (int i = -Around; i <= Around; i++)
		{
			for (int j = -Around; j <= Around; j++)
			{
				Main.tile[x + i, y + j].CopyFrom(copy[i + Around, j + Around]);
			}
		}
	}

	private static List<(int X, int Y, Tile Tile)> Changed(Tile[,] before, int x, int y, int type)
	{
		List<(int, int, Tile)> cells = new List<(int, int, Tile)>();
		bool any = false;
		for (int i = -Around; i <= Around; i++)
		{
			for (int j = -Around; j <= Around; j++)
			{
				Tile was = before[i + Around, j + Around];
				Tile now = Main.tile[x + i, y + j];
				if (was.active() == now.active() && was.type == now.type && (!now.active() || !Main.tileFrameImportant[now.type] || (was.frameX == now.frameX && was.frameY == now.frameY)))
				{
					continue;
				}
				any |= now.active();
				Tile copy = new Tile();
				copy.CopyFrom(now);
				cells.Add((x + i, y + j, copy));
			}
		}
		if (!any)
		{
			cells.Clear();
		}
		return cells;
	}

	public static void OnTileSquare(int x, int y, int width, int height)
	{
		if (_direct.Type > 0 && _direct.Area == new Rectangle(x, y, width, height) && Main.GameUpdateCount - _direct.Time < 180 && OnTShock)
		{
			Tile back = Framing.GetTileSafely(x + width / 2, y + height - 1);
			if (!back.active() || back.type != _direct.Type)
			{
				_refused[IsGem(_direct.Type) ? Gems : Key(_direct.Type, _directStyle)] = Main.GameUpdateCount;
				if (_undo != null)
				{
					foreach ((int X, int Y, Tile Tile) cell in _undo)
					{
						Main.tile[cell.X, cell.Y].CopyFrom(cell.Tile);
					}
					_undo = null;
				}
				ClientChat.Error(L10n.F("This server doesn't let you place {0}. An admin can allow it with the permission {1}.", Kinds[_direct.Type].Name, "tshock.ignore.sendtilesquare"));
			}
			_direct = default;
		}
		if (Main.netMode != 1 || _sent.Count == 0)
		{
			return;
		}
		_sent.RemoveAll(p => Main.GameUpdateCount - p.Time > 300);
		if (width != 4 || height != 4)
		{
			_sent.RemoveAll(p => p.X >= x && p.X < x + width && p.Y >= y && p.Y < y + height);
			return;
		}
		int at = _sent.FindIndex(p => !p.Answered && p.X == x + 2 && p.Y == y + 2);
		if (at < 0)
		{
			at = _sent.FindIndex(p => p.X == x + 2 && p.Y == y + 2);
			if (at < 0)
			{
				return;
			}
			_sent.RemoveAt(at);
		}
		else
		{
			_sent[at].Echoes--;
		}
		for (int i = at; i < _sent.Count; i++)
		{
			foreach ((int X, int Y, Tile Tile) cell in _sent[i].Cells)
			{
				Main.tile[cell.X, cell.Y].CopyFrom(cell.Tile);
			}
		}
		for (int i = x - 1; i <= x + width; i++)
		{
			for (int j = y - 1; j <= y + height; j++)
			{
				Tile tile = Framing.GetTileSafely(i, j);
				if (tile.active() && !Main.tileFrameImportant[tile.type])
				{
					WorldGen.TileFrame(i, j, resetFrame: false, noBreak: true);
				}
			}
		}
	}

	public static void Reset()
	{
		_sent.Clear();
		_refused.Clear();
		_undo = null;
		_direct = default;
		_lastUse = 0;
	}

	#endregion

	#region Preview

	public static void Draw(SpriteBatch sb)
	{
		Player player = Main.LocalPlayer;
		CrazyRod.Update(player);
		if (!Active(player.HeldItem) || !Preview || Main.gameMenu || player.dead || player.mouseInterface || Main.mapFullscreen || player.gravDir < 0f || player.HeldItem.createTile >= 0)
		{
			return;
		}
		int x = Player.tileTargetX;
		int y = Player.tileTargetY;
		string why = Blocked(player, Tile, x, y, Style);
		if (why == null && _failed != null && _failedAt == new Point(x, y))
		{
			why = _failed;
		}
		bool can = why == null || (why == "Already there" && CrazyRod.Is(player.HeldItem));
		TileKind kind = Current;
		TileObjectData data = kind.Object ? TileObjectData.GetTileData(kind.Type, kind.Style) : null;
		if (data != null)
		{
			x -= data.Origin.X;
			y -= data.Origin.Y;
		}
		float zoom = Main.GameViewMatrix.Zoom.X / Main.UIScale;
		Vector2 at = Vector2.Transform(new Vector2(x, y) * 16f - Main.screenPosition, Main.GameViewMatrix.ZoomMatrix) / Main.UIScale;
		float pulse = 0.5f + 0.12f * (float)Math.Sin(Main.GlobalTimeWrappedHourly * 5f);
		DrawTile(sb, kind, at, zoom, (can ? Color.White : new Color(255, 110, 110)) * pulse);
		Color edge = (can ? (CrazyRod.Is(player.HeldItem) ? CrazyRod.Violet : new Color(150, 230, 255)) : new Color(255, 90, 90)) * 0.8f;
		int w = (int)(kind.Width * 16 * zoom);
		int h = (int)(kind.Height * 16 * zoom);
		int line = Math.Max(1, (int)Math.Round(zoom));
		Rectangle box = new Rectangle((int)at.X, (int)at.Y, w, h);
		Texture2D pixel = TextureAssets.MagicPixel.Value;
		sb.Draw(pixel, new Rectangle(box.X, box.Y, w, line), new Rectangle(0, 0, 1, 1), edge);
		sb.Draw(pixel, new Rectangle(box.X, box.Bottom - line, w, line), new Rectangle(0, 0, 1, 1), edge);
		sb.Draw(pixel, new Rectangle(box.X, box.Y, line, h), new Rectangle(0, 0, 1, 1), edge);
		sb.Draw(pixel, new Rectangle(box.Right - line, box.Y, line, h), new Rectangle(0, 0, 1, 1), edge);
		if (!can && why != "Already there")
		{
			Utils.DrawBorderString(sb, L10n.T(why), new Vector2(box.Center.X, box.Y - 6), new Color(255, 170, 170), 0.75f, 0.5f, 1f);
		}
	}

	public static void DrawTile(SpriteBatch sb, TileKind kind, Vector2 at, float scale, Color color)
	{
		Main.instance.LoadTiles(kind.Type);
		Texture2D texture = TextureAssets.Tile[kind.Type].Value;
		if (!kind.Object)
		{
			sb.Draw(texture, at, new Rectangle(162, 54, 16, 16), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
			return;
		}
		TileObjectData data = TileObjectData.GetTileData(kind.Type, kind.Style);
		int stepX = ((data != null) ? (data.CoordinateWidth + data.CoordinatePadding) : 18);
		Point start = FrameOf(kind.Type, data, kind.Style);
		int left = start.X;
		int top = start.Y;
		for (int j = 0; j < kind.Height; j++)
		{
			int height = (data != null && j < data.CoordinateHeights.Length) ? data.CoordinateHeights[j] : 16;
			for (int i = 0; i < kind.Width; i++)
			{
				sb.Draw(texture, at + new Vector2(i, j) * 16f * scale, new Rectangle(left + i * stepX, top, 16, height), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
			}
			top += height + ((data != null) ? data.CoordinatePadding : 2);
		}
	}

	#endregion

	internal static void Command(CommandContext command)
	{
		string text = string.Join(" ", command.Parts.Skip(1)).Trim();
		string word = text.ToLowerInvariant();
		if (word == "replace")
		{
			Replace = !Replace;
			ClientSettings.Save();
			ClientChat.Info(Replace ? "Your Ice Rod replaces the blocks already there." : "Your Ice Rod only fills empty spots.");
			return;
		}
		if (word.Length == 0 || word == "on" || word == "off")
		{
			SetEnabled((word.Length == 0) ? !Enabled : (word == "on"));
			if (!Enabled)
			{
				ClientChat.Info("Your Ice Rod is a normal one again.");
				return;
			}
		}
		else
		{
			string[] numbers = word.TrimStart('#').Split(new[] { ':', ' ' }, StringSplitOptions.RemoveEmptyEntries);
			if (numbers.Length == 2 && int.TryParse(numbers[0], out int tile) && int.TryParse(numbers[1], out int style) && tile >= 0 && tile < TileID.Count && style >= 0 && style < 256)
			{
				Enabled = true;
				Tile = tile;
				Style = style;
				ClientSettings.Save();
				ClientChat.Info(L10n.F("Your Ice Rod places {0} (#{1}).", Current.Name, Current.Id) + (Holding(command.Player) ? "" : (" " + L10n.T("Hold an Ice Rod and left click."))));
				return;
			}
			List<TileKind> found = Find(text);
			if (int.TryParse(word.TrimStart('#'), out int id) && (id < 0 || id >= TileID.Count))
			{
				ClientChat.Error(L10n.F("Tile ids go from 0 to {0}.", TileID.Count - 1));
				return;
			}
			if (found.Count == 0)
			{
				ClientChat.Error(L10n.F("No tile is called {0}.", text));
				return;
			}
			Enabled = true;
			Pick(found[0]);
		}
		ClientChat.Info(L10n.F("Your Ice Rod places {0} (#{1}).", Current.Name, Current.Id) + (Holding(command.Player) ? "" : (" " + L10n.T("Hold an Ice Rod and left click."))));
	}
}
