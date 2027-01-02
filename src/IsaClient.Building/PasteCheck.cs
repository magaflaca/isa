using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using IsaClient.Core;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;

namespace IsaClient.Building;

public static class PasteCheck
{
	private const int Side = 4;

	private const int MostWaiting = 400;

	private const int GiveUpMs = 5000;

	[Setting("PasteCheckServer")]
	public static bool Enabled = true;

	private sealed class Square
	{
		public Queue<(Point At, Square Square)> Answers;

		public readonly (bool Active, ushort Type, ushort Wall)[] Before = new (bool, ushort, ushort)[Side * Side];
	}

	private static readonly object Sync = new object();

	private static readonly Dictionary<Point, Square> Waiting = new Dictionary<Point, Square>();

	private static int _running;

	private static bool _listening;

	public static bool Running => Volatile.Read(ref _running) > 0;

	public static bool Usable => Enabled && Main.netMode == 1 && !Main.gameMenu && ServerDetection.OnTshockServer;

	public static void Start(Rectangle area, bool keepsBlocks)
	{
		if (Usable)
		{
			Task.Run(() => Run(area, keepsBlocks));
		}
	}

	internal static void Run(Rectangle area, bool keepsBlocks)
	{
		if (!Usable || PasteUndo.Stopping)
		{
			return;
		}
		Interlocked.Increment(ref _running);
		try
		{
			int refused = Ask(area, keepsBlocks);
			if (refused > 0)
			{
				ClientChat.Notice($"{refused} blocks or walls of this paste were only on your screen, the server doesn't have them: they were taken off." + (Selection.PasteInTShock ? "" : " Try with Paste on TShock turned on (Building > Paste)."));
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		finally
		{
			if (Interlocked.Decrement(ref _running) == 0 && Selection.ConcurrentPastes <= 0)
			{
				Selection.CancelPaste = false;
			}
		}
	}

	private static int Ask(Rectangle area, bool keepsBlocks)
	{
		Listen();
		HashSet<Point> mine = new HashSet<Point>();
		Queue<(Point At, Square Square)> answers = new Queue<(Point, Square)>();
		int refused = 0;
		int sent = 0;
		int right = Math.Min(area.Right, Main.maxTilesX - 10);
		int bottom = Math.Min(area.Bottom, Main.maxTilesY - 10);
		for (int x = Math.Max(10, area.X); x < right; x += Side)
		{
			for (int y = Math.Max(10, area.Y); y < bottom; y += Side)
			{
				if (Stopped())
				{
					Forget(mine);
					return refused;
				}
				Square square = Read(x, y, out bool empty);
				if (empty && keepsBlocks)
				{
					continue;
				}
				square.Answers = answers;
				Point at = new Point(x, y);
				lock (Sync)
				{
					Waiting[at] = square;
				}
				mine.Add(at);
				NetMessage.SendTileSquare(-1, x, y, Side, Side);
				if (++sent % Math.Max(1, PacketPacing.TilePacketRate) == 0)
				{
					Thread.Sleep(PacketPacing.TilePacketMaxMode ? 500 : 100);
				}
				while (PacketPacing.ServerSilentGuard && !Stopped())
				{
					Thread.Sleep(100);
				}
				refused += Collect(mine, answers);
				while (mine.Count >= MostWaiting)
				{
					if (!WaitForAnswer(mine, answers, ref refused))
					{
						Forget(mine);
						return refused;
					}
				}
			}
		}
		while (mine.Count > 0 && WaitForAnswer(mine, answers, ref refused))
		{
		}
		Forget(mine);
		return refused;
	}

	private static bool WaitForAnswer(HashSet<Point> mine, Queue<(Point At, Square Square)> answers, ref int refused)
	{
		int had = mine.Count;
		for (int waited = 0; waited < GiveUpMs; waited += 20)
		{
			if (Stopped())
			{
				return false;
			}
			Thread.Sleep(20);
			refused += Collect(mine, answers);
			if (mine.Count < had)
			{
				return true;
			}
		}
		return false;
	}

	private static bool Stopped()
	{
		return Main.gameMenu || Main.netMode != 1 || PasteUndo.Stopping || Selection.CancelPaste;
	}

	private static Square Read(int x, int y, out bool empty)
	{
		Square square = new Square();
		empty = true;
		for (int i = 0; i < Side * Side; i++)
		{
			Tile tile = IsaClient.Rendering.MissingTiles.ForReading(x + i / Side, y + i % Side);
			square.Before[i] = (tile.active(), tile.type, tile.wall);
			empty &= !tile.active() && tile.wall == 0;
		}
		return square;
	}

	private static int Collect(HashSet<Point> mine, Queue<(Point At, Square Square)> answers)
	{
		int refused = 0;
		while (true)
		{
			(Point At, Square Square) answer;
			lock (Sync)
			{
				if (answers.Count == 0)
				{
					return refused;
				}
				answer = answers.Dequeue();
			}
			mine.Remove(answer.At);
			for (int i = 0; i < Side * Side; i++)
			{
				int x = answer.At.X + i / Side;
				int y = answer.At.Y + i % Side;
				Tile tile = IsaClient.Rendering.MissingTiles.ForReading(x, y);
				(bool active, ushort type, ushort wall) = answer.Square.Before[i];
				if (active != tile.active() || (active && type != tile.type) || wall != tile.wall)
				{
					refused++;
					Main.Map.UpdateLighting(x, y, byte.MaxValue);
					Main.refreshMap = true;
				}
			}
		}
	}

	private static void Forget(HashSet<Point> mine)
	{
		lock (Sync)
		{
			foreach (Point at in mine)
			{
				Waiting.Remove(at);
			}
		}
	}

	private static void Listen()
	{
		if (!_listening)
		{
			_listening = true;
			MessageBuffer.OnTileChangeReceived += OnSquare;
		}
	}

	private static void OnSquare(int x, int y, int count, TileChangeType type)
	{
		if (count != Side)
		{
			return;
		}
		Point at = new Point(x, y);
		Square square;
		lock (Sync)
		{
			if (!Waiting.TryGetValue(at, out square))
			{
				return;
			}
			Waiting.Remove(at);
		}
		Main.QueueMainThreadAction(delegate
		{
			lock (Sync)
			{
				square.Answers.Enqueue((at, square));
			}
		});
	}
}
