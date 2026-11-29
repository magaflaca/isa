using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IsaClient.Core;
using IsaClient.MultiClient;
using Microsoft.Xna.Framework;
using Terraria;

namespace IsaClient.Networking;

/// <summary>
/// More of the map while peeking (PeekJoin). The only map request a server takes from an unspawned player is the join's
/// own (packet 8), which brings 6x4 sections around the point asked for. While you walk or teleport the area under the
/// camera is asked for (Follow, on by default), and .peekmap asks for an area or the whole map. Vanilla servers answer
/// the request again on this connection. TShock answers it once per join, so there each area comes from a hidden join
/// in the background (a map only ClientSession that leaves at the spawn), and its sections are put into this world.
/// </summary>
public static class PeekMap
{
	public const string Commands = ".peekmap [x y | all | stop]   .peekfollow   .peekwlddown   .revmap   .peektalk [name]";

	private const byte MapRequestPacket = 8;

	private const int AnswerTimeoutTicks = 60 * 4;

	private const int RequestCooldownTicks = 30;

	private const int FetchTimeoutTicks = 60 * 20;

	private const int MaxFetchFailures = 3;

	private const int TileFramesPerTick = 8;

	private const string NoMoreMap = "The hidden joins for the map keep failing on this server, no more of the map is asked for.";

	[Setting("PeekFollowMap")]
	public static bool Follow = true;

	private static readonly List<Point> _pending = new List<Point>();

	private static bool? _serverAnswersAgain;

	private static Point _waiting;

	private static int _waitTimer;

	private static int _cooldown;

	private static bool _announceDone;

	private static ClientSession _fetch;

	private static bool _fetchGotMap;

	private static int _fetchTimer;

	private static int _fetchFailures;

	private static readonly ConcurrentQueue<byte[]> _arrived = new ConcurrentQueue<byte[]>();

	public static int AreasLeft => _pending.Count;

	public static int LoadedSections => Main.sectionManager == null ? 0 : AllSections().Count(s => Main.sectionManager.SectionLoaded(s.X, s.Y));

	public static int TotalSections => Main.maxSectionsX * Main.maxSectionsY;

	public static void OnConnectionStarting()
	{
		_fetch?.Disconnect("peek ended");
		_fetch = null;
		_fetchFailures = 0;
		while (_arrived.TryDequeue(out _))
		{
		}
		_pending.Clear();
		_serverAnswersAgain = null;
		_waitTimer = 0;
		_cooldown = 0;
		_announceDone = false;
	}

	public static void Update()
	{
		if (!PeekJoin.Active)
		{
			return;
		}
		PutArrivedSections();
		if (_waitTimer > 0)
		{
			WaitForAnswer();
			return;
		}
		if (_fetch != null)
		{
			WatchFetch();
			return;
		}
		if (_cooldown > 0)
		{
			_cooldown--;
			return;
		}
		_pending.RemoveAll(AreaLoaded);
		if (_pending.Count > 0)
		{
			Ask(_pending[0]);
			return;
		}
		if (_announceDone)
		{
			_announceDone = false;
			ClientChat.Info("Map: " + LoadedSections + " of " + TotalSections + " sections.");
		}
		if (Follow)
		{
			Point camera = CameraTile();
			if (!AreaLoaded(camera))
			{
				Ask(camera);
			}
		}
	}

	private static void Ask(Point point)
	{
		_cooldown = RequestCooldownTicks;
		if (_serverAnswersAgain == false)
		{
			if (_fetchFailures < MaxFetchFailures)
			{
				_pending.Remove(point);
				Fetch(point);
			}
			return;
		}
		_waiting = point;
		_waitTimer = AnswerTimeoutTicks;
		NetMessage.SendData(MapRequestPacket, -1, -1, null, point.X, point.Y, Main.LocalPlayer.team);
	}

	private static void WaitForAnswer()
	{
		if (AreaLoaded(_waiting))
		{
			_waitTimer = 0;
			_serverAnswersAgain = true;
			_pending.Remove(_waiting);
			return;
		}
		if (--_waitTimer > 0)
		{
			return;
		}
		_serverAnswersAgain = false;
		ClientChat.Notice("This server sends the map only with a join (TShock): it comes from hidden joins in the background now.");
	}

	/// <summary>A hidden join that asks for the area around the point and leaves at the spawn.</summary>
	private static void Fetch(Point point)
	{
		ClientSession session = new ClientSession(0, "Peek" + Main.rand.Next(1000, 10000), Guid.NewGuid().ToString())
		{
			MapOnly = point
		};
		session.OnMapReceived += delegate(ClientSession done)
		{
			foreach (byte[] frame in done.Journal.OrderedFrom(0))
			{
				if (frame[2] == 10 || frame[2] == 11)
				{
					_arrived.Enqueue(frame);
				}
			}
			_fetchGotMap = true;
		};
		_fetch = session;
		_fetchGotMap = false;
		_fetchTimer = FetchTimeoutTicks;
		session.Connect(Netplay.ServerIPText, Netplay.ListenPort, Netplay.ServerPassword);
	}

	private static void WatchFetch()
	{
		if (_fetch.State != ClientSessionState.Disconnected)
		{
			if (--_fetchTimer <= 0)
			{
				_fetch.Disconnect("timed out");
			}
			return;
		}
		if (_fetchGotMap)
		{
			_fetchFailures = 0;
		}
		else if (++_fetchFailures >= MaxFetchFailures)
		{
			_pending.Clear();
			ClientChat.Notice(NoMoreMap + " (" + _fetch.StatusText + ")");
		}
		_fetch = null;
	}

	/// <summary>On the main thread, the sections the hidden joins received go into the world as if this connection got them.</summary>
	private static void PutArrivedSections()
	{
		for (int i = 0; i < TileFramesPerTick && _arrived.TryDequeue(out byte[] frame); i++)
		{
			try
			{
				using MemoryStream stream = new MemoryStream(frame, 3, frame.Length - 3, writable: false);
				if (frame[2] == 10)
				{
					NetMessage.DecompressTileBlock(stream);
				}
				else
				{
					using BinaryReader reader = new BinaryReader(stream);
					WorldGen.SectionTileFrame(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
				}
			}
			catch (Exception ex)
			{
				ClientLog.LogException(ex);
			}
		}
	}

	/// <summary>.peekmap [x y | all | stop]</summary>
	internal static void Command(CommandContext command)
	{
		if (!PeekJoin.Active)
		{
			ClientChat.Error(PeekJoin.OnlyWhilePeeking);
			return;
		}
		if (_fetchFailures >= MaxFetchFailures)
		{
			ClientChat.Error(NoMoreMap);
			return;
		}
		string first = command.ArgumentCount > 0 ? command.Parts[1].ToLowerInvariant() : "";
		if (first == "stop")
		{
			_pending.Clear();
			ClientChat.Info("Stopped asking for more of the map.");
			return;
		}
		if (first == "all")
		{
			Point camera = CameraTile();
			_pending.Clear();
			_pending.AddRange(WholeWorld().Where(p => !AreaLoaded(p)).OrderBy(p => Vector2.DistanceSquared(p.ToVector2(), camera.ToVector2())));
			_announceDone = true;
			ClientChat.Info("Asking for the whole map: " + _pending.Count + " areas, " + LoadedSections + " of " + TotalSections + " sections already here. .peekmap stop to stop.");
			return;
		}
		Point point = CameraTile();
		if (command.ArgumentCount >= 2)
		{
			if (!int.TryParse(command.Parts[1], out int x) || !int.TryParse(command.Parts[2], out int y))
			{
				ClientChat.Error("Usage: .peekmap [x y | all | stop]");
				return;
			}
			point = Clamp(x, y);
		}
		if (AreaLoaded(point))
		{
			ClientChat.Info("That area is already here.");
			return;
		}
		_pending.Insert(0, point);
		_announceDone = true;
		ClientChat.Info("Asking for the area around " + point.X + ", " + point.Y + ".");
	}

	/// <summary>.peekfollow</summary>
	internal static void FollowCommand(CommandContext command)
	{
		Follow = !Follow;
		ClientSettings.Save();
		ClientChat.Info("Peeking: the map under the camera is " + (Follow ? "" : "no longer ") + "asked for as you move.");
	}

	/// <summary>The sections a map request for this tile brings (as the server picks them: 2 left, 3 right, 1 up, 2 down).</summary>
	private static IEnumerable<Point> RequestedSections(Point tile)
	{
		int sectionX = Netplay.GetSectionX(tile.X);
		int sectionY = Netplay.GetSectionY(tile.Y);
		for (int x = Math.Max(0, sectionX - 2); x <= Math.Min(Main.maxSectionsX - 1, sectionX + 3); x++)
		{
			for (int y = Math.Max(0, sectionY - 1); y <= Math.Min(Main.maxSectionsY - 1, sectionY + 2); y++)
			{
				yield return new Point(x, y);
			}
		}
	}

	private static bool AreaLoaded(Point tile)
	{
		return RequestedSections(tile).All(s => Main.sectionManager.SectionLoaded(s.X, s.Y));
	}

	/// <summary>Request points whose areas cover every section.</summary>
	private static IEnumerable<Point> WholeWorld()
	{
		for (int x = 2; x - 2 < Main.maxSectionsX; x += 6)
		{
			for (int y = 1; y - 1 < Main.maxSectionsY; y += 4)
			{
				yield return Clamp(x * Main.sectionWidth + Main.sectionWidth / 2, y * Main.sectionHeight + Main.sectionHeight / 2);
			}
		}
	}

	private static IEnumerable<Point> AllSections()
	{
		for (int x = 0; x < Main.maxSectionsX; x++)
		{
			for (int y = 0; y < Main.maxSectionsY; y++)
			{
				yield return new Point(x, y);
			}
		}
	}

	private static Point CameraTile()
	{
		Vector2 center = Main.screenPosition + new Vector2(Main.screenWidth, Main.screenHeight) / 2f;
		return Clamp((int)(center.X / 16f), (int)(center.Y / 16f));
	}

	/// <summary>Inside the margin the server takes for a map request.</summary>
	private static Point Clamp(int x, int y)
	{
		return new Point(Utils.Clamp(x, 10, Main.maxTilesX - 10), Utils.Clamp(y, 10, Main.maxTilesY - 10));
	}
}
