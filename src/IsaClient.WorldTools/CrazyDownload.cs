using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using IsaClient.Core;
using IsaClient.Movement;

namespace IsaClient.WorldTools;

public static class CrazyDownload
{
	private const int SectionWidth = 200;

	private const int SectionHeight = 150;

	private const int Reach = 1;

	private const int Span = Reach * 2 + 1;

	private const double ResendSeconds = 2.5;

	private const double SkipSeconds = 8.0;

	private const int PositionEveryTicks = 15;

	private static List<Point> _stops;

	private static int _index;

	private static Vector2 _home;

	private static Vector2 _spot;

	private static long _arrivedUtcTicks;

	private static long _resentUtcTicks;

	private static int _skipped;

	private static int _ticks;

	public static bool Active => _stops != null;

	public static void Toggle()
	{
		if (Active)
		{
			Finish(download: false);
			ClientChat.Info("World tour canceled. You are back where you started.");
			return;
		}
		if (Main.netMode != 1 || Main.gameMenu || !Netplay.Connection.IsActive || Main.sectionManager == null)
		{
			ClientChat.Error("You can only do this in an online game.");
			return;
		}
		if (IsaClient.Networking.PeekJoin.Active)
		{
			ClientChat.Error("Not while peeking: the server doesn't see your player move. Use .peekwlddown.");
			return;
		}
		if (MapReveal.IsRevealing || MapReveal.IsSaving)
		{
			ClientChat.Error("A map reveal or world download is already running.");
			return;
		}
		_stops = PlanStops();
		if (_stops.Count == 0)
		{
			_stops = null;
			ClientChat.Info("Every section is already loaded. Downloading the world.");
			MapReveal.RefreshMap();
			MapReveal.StartWorldDownload(revealFirst: false);
			return;
		}
		_home = Main.LocalPlayer.position;
		_index = -1;
		_skipped = 0;
		_ticks = 0;
		ClientChat.Info("World tour: your player visits " + _stops.Count + " spots so the server sends every section, then the world is downloaded. Use .crazywlddown again to cancel.");
		Next();
	}

	private static List<Point> PlanStops()
	{
		List<Point> stops = new List<Point>();
		int columns = (Main.maxSectionsX + Span - 1) / Span;
		int rows = (Main.maxSectionsY + Span - 1) / Span;
		for (int c = 0; c < columns; c++)
		{
			int sx = Math.Min(c * Span + Reach, Main.maxSectionsX - 1 - Reach);
			for (int r = 0; r < rows; r++)
			{
				int row = (c % 2 == 0) ? r : (rows - 1 - r);
				int sy = Math.Min(row * Span + Reach, Main.maxSectionsY - 1 - Reach);
				Point stop = new Point(Math.Max(0, sx), Math.Max(0, sy));
				if (!stops.Contains(stop) && !AllLoaded(stop))
				{
					stops.Add(stop);
				}
			}
		}
		return stops;
	}

	private static bool AllLoaded(Point stop)
	{
		for (int x = stop.X - Reach; x <= stop.X + Reach; x++)
		{
			for (int y = stop.Y - Reach; y <= stop.Y + Reach; y++)
			{
				if (x >= 0 && y >= 0 && x < Main.maxSectionsX && y < Main.maxSectionsY && !Main.sectionManager.SectionLoaded(x, y))
				{
					return false;
				}
			}
		}
		return true;
	}

	private static void Next()
	{
		do
		{
			_index++;
		}
		while (_index < _stops.Count && AllLoaded(_stops[_index]));
		if (_index >= _stops.Count)
		{
			Finish(download: true);
			return;
		}
		Point stop = _stops[_index];
		int tileX = Utils.Clamp(stop.X * SectionWidth + SectionWidth / 2, 50, Main.maxTilesX - 50);
		int tileY = Utils.Clamp(stop.Y * SectionHeight + SectionHeight / 2, 50, Main.maxTilesY - 50);
		TeleportTools.TeleportToTile(tileX, tileY);
		_spot = Main.LocalPlayer.position;
		_arrivedUtcTicks = _resentUtcTicks = DateTime.UtcNow.Ticks;
		if (_index > 0 && _index % 10 == 0)
		{
			ClientChat.Info("World tour: spot " + _index + " of " + _stops.Count + ", " + MapReveal.CountUnloadedSections() + " sections left.");
		}
	}

	public static void Update()
	{
		if (!Active)
		{
			return;
		}
		if (Main.gameMenu || Main.netMode != 1 || !Netplay.Connection.IsActive || Main.sectionManager == null)
		{
			_stops = null;
			return;
		}
		Player me = Main.LocalPlayer;
		me.position = _spot;
		me.velocity = Vector2.Zero;
		me.fallStart = (int)(me.position.Y / 16f);
		me.noFallDmg = true;
		me.immune = true;
		me.immuneTime = Math.Max(me.immuneTime, 2);
		if (++_ticks % PositionEveryTicks == 0)
		{
			NetMessage.SendData(13, -1, -1, null, Main.myPlayer);
		}
		if (AllLoaded(_stops[_index]))
		{
			Next();
			return;
		}
		long now = DateTime.UtcNow.Ticks;
		if (now - _arrivedUtcTicks >= TimeSpan.FromSeconds(SkipSeconds).Ticks)
		{
			_skipped++;
			Next();
		}
		else if (now - _resentUtcTicks >= TimeSpan.FromSeconds(ResendSeconds).Ticks)
		{
			_resentUtcTicks = now;
			NetMessage.SendData(13, -1, -1, null, Main.myPlayer);
		}
	}

	private static void Finish(bool download)
	{
		_stops = null;
		Player me = Main.LocalPlayer;
		me.position = _home;
		me.velocity = Vector2.Zero;
		me.fallStart = (int)(me.position.Y / 16f);
		me.noFallDmg = true;
		NetMessage.SendData(13, -1, -1, null, Main.myPlayer);
		if (!download)
		{
			return;
		}
		int left = MapReveal.CountUnloadedSections();
		ClientChat.Info("World tour done" + (_skipped > 0 ? " (" + _skipped + " spots did not answer)" : "") + (left > 0 ? ", " + left + " sections never came" : "") + ". Revealing the map and downloading the world.");
		MapReveal.RefreshMap();
		MapReveal.StartWorldDownload(revealFirst: false);
	}
}
