using System;
using System.Collections.Generic;
using IsaClient.Core;
using IsaClient.Movement;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ObjectData;

namespace IsaClient.WorldTools;

public static class Wireless
{
	private sealed class Trace
	{
		public int Color;

		public List<Point> Cells;

		public uint Time;

		public Point Aim;

		public bool WaitsForSensor;
	}

	private const int ServerReach = 31;

	private const int Farthest = 60;

	private const uint EchoTime = 120;

	private const uint CleanEvery = 60;

	private static readonly int[] Colors = { 4, 1, 2, 3 };

	private static readonly byte[] PlaceAction = { 0, 5, 10, 12, 16 };

	private static readonly byte[] CutAction = { 0, 6, 11, 13, 17 };

	private static readonly Point[] Sides = { new Point(0, -1), new Point(-1, 0), new Point(1, 0), new Point(0, 1) };

	private static readonly HashSet<int> NeedsPair = new HashSet<int> { TileID.Teleporter, TileID.InletPump, TileID.OutletPump };

	private static readonly HashSet<int> PartMatters = new HashSet<int> { TileID.Cannon, TileID.SnowballLauncher };

	private static readonly HashSet<int> Doors = new HashSet<int> { TileID.ClosedDoor, TileID.OpenDoor, TileID.TrapdoorClosed, TileID.TrapdoorOpen, TileID.TallGateClosed, TileID.TallGateOpen };

	private static readonly HashSet<int> AlsoWired = new HashSet<int> { TileID.WaterCandle, TileID.PlatinumCandle, TileID.PeaceCandle, TileID.ShadowCandle, TileID.LunarMonolith, TileID.Timers };

	private static readonly List<Trace> _traces = new List<Trace>();

	private static readonly Dictionary<Point, uint> _leftSensors = new Dictionary<Point, uint>();

	[Setting("ActivateWithoutWires")]
	public static bool RightClick;

	[Setting("UltraActuationRod")]
	public static bool UltraRod;

	private static bool _usedThisPress;

	private static bool _sensorRefused;

	internal static void Command(CommandContext command)
	{
		string way = (command.Parts.Length > 1) ? command.Parts[1].ToLowerInvariant() : "";
		if (way == "click")
		{
			RightClick = !RightClick;
			ClientSettings.Save();
			ClientChat.Info(RightClick ? "Right click activates lamps, statues, traps and the rest without wires." : "Right click no longer activates things without wires.");
			return;
		}
		if (way != "")
		{
			ClientChat.Error("Usage: .activate [click]");
			return;
		}
		Point at = Main.MouseWorld.ToTileCoordinates();
		string error = Activate(at.X, at.Y);
		if (error != null)
		{
			ClientChat.Error(error);
		}
	}

	public static bool OnRightClick(int x, int y)
	{
		return RightClick && Use(x, y);
	}

	internal static void UltraRodCommand(CommandContext command)
	{
		UltraRod = !UltraRod;
		ClientSettings.Save();
		ClientChat.Info(UltraRod ? "Ultra Actuation Rod on: it actuates any solid block, and activates statues, explosives, lamps, traps and the rest without wires." : "Ultra Actuation Rod off.");
	}

	public static bool OnUltraRod(Player player, int x, int y)
	{
		if (!UltraRod)
		{
			return false;
		}
		bool newPress = !player.ActuationRodLock;
		if (newPress)
		{
			_usedThisPress = false;
		}
		if (_usedThisPress)
		{
			return true;
		}
		Tile tile = Framing.GetTileSafely(x, y);
		if (!tile.active() || !Wirable(tile.type) || NeedsPair.Contains(tile.type) || Doors.Contains(tile.type))
		{
			return false;
		}
		if (newPress)
		{
			player.ActuationRodLock = true;
			_usedThisPress = true;
			if (Use(x, y))
			{
				UltraActivator.Sparkle(x, y);
			}
		}
		return true;
	}

	private static bool Use(int x, int y)
	{
		if (!CanActivate(Framing.GetTileSafely(x, y)))
		{
			return false;
		}
		string error = Activate(x, y);
		if (error != null)
		{
			ClientChat.Error(error);
		}
		return true;
	}

	public static bool CanActivate(Tile tile)
	{
		return tile.active() && (tile.actuator() || (Wirable(tile.type) && !NeedsPair.Contains(tile.type) && !Doors.Contains(tile.type)));
	}

	private static bool HeldAsDead => Main.netMode == 1 && Vanish.HiddenAsDead && ServerDetection.OnTshockServer;

	private static bool Wirable(int type)
	{
		return TileID.Sets.Wiring.IsAMechanism[type] || TileID.Sets.Campfires[type] || TileID.Sets.Torches[type] || AlsoWired.Contains(type);
	}

	public static string Activate(int x, int y)
	{
		if (!WorldGen.InWorld(x, y, 10) || Main.tile[x, y] == null || !Main.tile[x, y].active())
		{
			return "Point at something to activate.";
		}
		if (Main.LocalPlayer.dead)
		{
			return "You can't activate things while you are dead.";
		}
		if (HeldAsDead)
		{
			return "With Vanish on, this server has you as dead and takes no changes from you. Use .vanish buff or .vanish off first.";
		}
		Tile tile = Main.tile[x, y];
		if (!Wirable(tile.type) && tile.actuator())
		{
			Wiring.Actuate(x, y);
			NetMessage.SendData(17, -1, -1, null, 19, x, y);
			return null;
		}
		if (NeedsPair.Contains(tile.type))
		{
			return "Teleporters and pumps work in pairs: they need their wire.";
		}
		if (Doors.Contains(tile.type))
		{
			return "Doors open with a right click.";
		}
		if (!Wirable(tile.type))
		{
			return "Wires do nothing to that.";
		}
		List<Point> parts = Parts(x, y);
		bool oneCell = PartMatters.Contains(tile.type);
		List<Point> target = oneCell ? new List<Point> { new Point(x, y) } : parts;
		HashSet<Point> ownColumn = new HashSet<Point>(oneCell ? parts.FindAll(p => p.X == x) : parts);
		foreach (int color in Colors)
		{
			List<Point> path = FindPath(target, ownColumn, color);
			if (path != null)
			{
				Fire(path, color, new Point(x, y));
				return null;
			}
		}
		return "There is no free spot close enough to activate it from.";
	}

	private static List<Point> Parts(int x, int y)
	{
		Tile tile = Main.tile[x, y];
		List<Point> parts = new List<Point>();
		TileObjectData data = Main.tileFrameImportant[tile.type] ? TileObjectData.GetTileData(tile) : null;
		if (data == null || tile.frameX < 0 || tile.frameY < 0)
		{
			parts.Add(new Point(x, y));
			return parts;
		}
		int column = tile.frameX % data.CoordinateFullWidth / (data.CoordinateWidth + data.CoordinatePadding);
		int left = tile.frameY % data.CoordinateFullHeight;
		int row = 0;
		while (row < data.Height - 1 && left >= data.CoordinateHeights[row] + data.CoordinatePadding)
		{
			left -= data.CoordinateHeights[row] + data.CoordinatePadding;
			row++;
		}
		for (int i = x - column; i < x - column + data.Width; i++)
		{
			for (int j = y - row; j < y - row + data.Height; j++)
			{
				if (WorldGen.InWorld(i, j, 5) && Main.tile[i, j].active() && Main.tile[i, j].type == tile.type)
				{
					parts.Add(new Point(i, j));
				}
			}
		}
		if (parts.Count == 0)
		{
			parts.Add(new Point(x, y));
		}
		return parts;
	}

	private static List<Point> FindPath(List<Point> target, HashSet<Point> own, int color)
	{
		Dictionary<Point, Point> from = new Dictionary<Point, Point>();
		Queue<Point> next = new Queue<Point>();
		foreach (Point part in target)
		{
			if (Isolated(part.X, part.Y, color))
			{
				from[part] = part;
				next.Enqueue(part);
			}
		}
		Point center = target[0];
		while (next.Count > 0)
		{
			Point at = next.Dequeue();
			if (CanHoldTrigger(at.X, at.Y))
			{
				List<Point> path = new List<Point> { at };
				while (from[at] != at)
				{
					at = from[at];
					path.Add(at);
				}
				return path;
			}
			foreach (Point side in Sides)
			{
				Point to = new Point(at.X + side.X, at.Y + side.Y);
				if (from.ContainsKey(to) || Math.Abs(to.X - center.X) > Farthest || Math.Abs(to.Y - center.Y) > Farthest || !WorldGen.InWorld(to.X, to.Y, 10) || !(own.Contains(to) || LetsThrough(to.X, to.Y)) || !Isolated(to.X, to.Y, color))
				{
					continue;
				}
				from[to] = at;
				next.Enqueue(to);
			}
		}
		return null;
	}

	private static bool CanHoldTrigger(int x, int y)
	{
		Tile tile = Main.tile[x, y];
		if (tile.active() || tile.wire() || tile.wire2() || tile.wire3() || tile.wire4())
		{
			return false;
		}
		Point me = new Point((int)(Main.LocalPlayer.position.X / 16f), (int)(Main.LocalPlayer.position.Y / 16f));
		return Main.netMode != 1 || (Math.Abs(me.X - x) <= ServerReach && Math.Abs(me.Y - y) <= ServerReach);
	}

	private static bool LetsThrough(int x, int y)
	{
		Tile tile = Main.tile[x, y];
		return tile != null && !tile.actuator() && (!tile.active() || !Wirable(tile.type));
	}

	private static bool Isolated(int x, int y, int color)
	{
		if (Wired(x, y, color))
		{
			return false;
		}
		foreach (Point side in Sides)
		{
			if (Wired(x + side.X, y + side.Y, color))
			{
				return false;
			}
		}
		return true;
	}

	private static bool Wired(int x, int y, int color)
	{
		Tile tile = Framing.GetTileSafely(x, y);
		return color switch
		{
			1 => tile.wire(),
			2 => tile.wire2(),
			3 => tile.wire3(),
			_ => tile.wire4(),
		};
	}

	private static void SetWire(Point at, int color, bool on)
	{
		Tile tile = Main.tile[at.X, at.Y];
		switch (color)
		{
		case 1:
			tile.wire(on);
			break;
		case 2:
			tile.wire2(on);
			break;
		case 3:
			tile.wire3(on);
			break;
		default:
			tile.wire4(on);
			break;
		}
	}

	private static void Fire(List<Point> path, int color, Point aim)
	{
		Point trigger = path[0];
		Tile spot = Main.tile[trigger.X, trigger.Y];
		Tile before = new Tile();
		before.CopyFrom(spot);
		bool online = Main.netMode == 1;
		bool track = online && _sensorRefused;
		bool wrench = online && color != 4;
		if (wrench || track)
		{
			TeleportTools.FakeNetMessage13(Main.LocalPlayer.position, 58);
		}
		if (wrench)
		{
			RawPackets.SendModifiedData(5, -1, -1, null, Main.myPlayer, 58f, 0f, ItemID.MulticolorWrench);
		}
		foreach (Point cell in path)
		{
			SetWire(cell, color, on: true);
			if (online)
			{
				NetMessage.SendData(17, -1, -1, null, PlaceAction[color], cell.X, cell.Y);
			}
		}
		spot.active(active: true);
		spot.type = TileID.LogicSensor;
		spot.frameX = 0;
		spot.frameY = 0;
		if (online)
		{
			if (track)
			{
				RawPackets.SendModifiedData(5, -1, -1, null, Main.myPlayer, 58f, 0f, ItemID.MinecartTrack);
				NetMessage.SendData(17, -1, -1, null, 1, trigger.X, trigger.Y, TileID.MinecartTrack);
				if (wrench)
				{
					RawPackets.SendModifiedData(5, -1, -1, null, Main.myPlayer, 58f, 0f, ItemID.MulticolorWrench);
				}
			}
			else
			{
				NetMessage.SendTileSquare(-1, trigger.X, trigger.Y);
			}
			NetMessage.SendData(59, -1, -1, null, trigger.X, trigger.Y);
			NetMessage.SendData(17, -1, -1, null, 4, trigger.X, trigger.Y);
		}
		else
		{
			Wiring.SetCurrentUser(Main.myPlayer);
			Wiring.HitSwitch(trigger.X, trigger.Y);
			Wiring.SetCurrentUser();
		}
		spot.CopyFrom(before);
		foreach (Point cell in path)
		{
			SetWire(cell, color, on: false);
			if (online)
			{
				NetMessage.SendData(17, -1, -1, null, CutAction[color], cell.X, cell.Y);
			}
		}
		if (wrench || track)
		{
			NetMessage.SendData(5, -1, -1, null, Main.myPlayer, 58f);
			NetMessage.SendData(13, -1, -1, null, Main.myPlayer);
		}
		if (online)
		{
			_traces.Add(new Trace { Color = color, Cells = path, Time = Main.GameUpdateCount, Aim = aim, WaitsForSensor = !track && ServerDetection.OnTshockServer });
		}
	}

	public static void OnTileSquare(int x, int y, int width, int height)
	{
		if (Main.netMode != 1 || _traces.Count == 0)
		{
			return;
		}
		_traces.RemoveAll(t => Main.GameUpdateCount - t.Time > EchoTime);
		Rectangle area = new Rectangle(x, y, width, height);
		Point? retry = null;
		if (width == 1 && height == 1)
		{
			Trace waiting = _traces.Find(t => t.WaitsForSensor && t.Cells[0] == new Point(x, y));
			if (waiting != null)
			{
				waiting.WaitsForSensor = false;
				if (!Main.tile[x, y].active() && !_sensorRefused)
				{
					_sensorRefused = true;
					retry = waiting.Aim;
				}
			}
		}
		foreach (Trace trace in _traces)
		{
			for (int i = 0; i < trace.Cells.Count; i++)
			{
				Point cell = trace.Cells[i];
				if (!area.Contains(cell))
				{
					continue;
				}
				SetWire(cell, trace.Color, on: false);
				Tile tile = Main.tile[cell.X, cell.Y];
				if (i == 0 && tile.active() && tile.type == TileID.LogicSensor)
				{
					if ((width > 1 || height > 1) && !_leftSensors.ContainsKey(cell))
					{
						_leftSensors[cell] = Main.GameUpdateCount + CleanEvery;
					}
					tile.active(active: false);
					tile.type = 0;
					tile.frameX = -1;
					tile.frameY = -1;
				}
			}
		}
		if (retry.HasValue)
		{
			Activate(retry.Value.X, retry.Value.Y);
		}
	}

	public static void Update()
	{
		if (_leftSensors.Count == 0 || Main.netMode != 1 || Main.LocalPlayer.dead || HeldAsDead)
		{
			return;
		}
		foreach (Point cell in new List<Point>(_leftSensors.Keys))
		{
			if (Main.GameUpdateCount < _leftSensors[cell])
			{
				continue;
			}
			_leftSensors.Remove(cell);
			_traces.Add(new Trace { Color = 4, Cells = new List<Point> { cell }, Time = Main.GameUpdateCount });
			NetMessage.SendData(17, -1, -1, null, 4, cell.X, cell.Y);
		}
	}

	public static void Reset()
	{
		_leftSensors.Clear();
		_traces.Clear();
		_sensorRefused = false;
	}
}
