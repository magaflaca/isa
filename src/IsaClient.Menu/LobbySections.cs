using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.UI;
using IsaClient.Core;

namespace IsaClient.Menu;

public static class LobbySections
{
	private const string StoreKey = "LobbySectionOrder";

	private static readonly string[] Default = { "servers", "local", "friends" };

	private static List<string> _order;

	private static string _pressed;

	private static float _pressY;

	private static bool _moving;

	private static int _droppedAt;

	private static readonly Dictionary<string, (Rectangle Box, int Tick)> Seen = new Dictionary<string, (Rectangle, int)>();

	private static List<string> Order
	{
		get
		{
			if (_order == null)
			{
				List<string> saved = null;
				try
				{
					saved = ClientSettings.Store.Get<List<string>>(StoreKey, null);
				}
				catch
				{
				}
				_order = (saved != null && saved.Count == Default.Length && Default.All(saved.Contains)) ? saved : Default.ToList();
			}
			return _order;
		}
	}

	private static string Group(int type)
	{
		return type switch
		{
			1 or 2 or 3 => "local",
			4 or 5 or 6 => "friends",
			7 or 8 or 9 => "servers",
			_ => null
		};
	}

	public static int Compare(int a, int b)
	{
		int byGroup = Rank(a).CompareTo(Rank(b));
		return (byGroup != 0) ? byGroup : a.CompareTo(b);
	}

	private static int Rank(int type)
	{
		int i = Order.IndexOf(Group(type));
		return (i < 0) ? Default.Length : i;
	}

	private static float MouseY => UserInterface.ActiveInstance?.MousePosition.Y ?? Main.mouseY;

	public static void Press(int type, bool collapsed)
	{
		_pressed = collapsed ? Group(type) : null;
		_pressY = MouseY;
		_moving = false;
	}

	public static void Track(int type, CalculatedStyle box)
	{
		string group = Group(type);
		if (group == null)
		{
			return;
		}
		Seen[group] = (new Rectangle((int)box.X, (int)box.Y, (int)box.Width, (int)box.Height), Environment.TickCount);
		if (_pressed != group)
		{
			return;
		}
		if (Main.mouseLeft)
		{
			if (!_moving && Math.Abs(MouseY - _pressY) > 6f)
			{
				_moving = true;
			}
			return;
		}
		if (_moving)
		{
			Drop(group);
			_droppedAt = Environment.TickCount;
		}
		_pressed = null;
		_moving = false;
	}

	public static bool SwallowClick(int type)
	{
		string group = Group(type);
		if (_pressed == group && _moving)
		{
			Drop(group);
			_pressed = null;
			_moving = false;
			_droppedAt = Environment.TickCount;
			return true;
		}
		_pressed = null;
		return Environment.TickCount - _droppedAt < 250;
	}

	private static List<string> Visible(string except)
	{
		int now = Environment.TickCount;
		return Order.Where(g => g != except && Seen.TryGetValue(g, out var s) && now - s.Tick < 500).ToList();
	}

	private static void Drop(string group)
	{
		float y = MouseY;
		List<string> others = Visible(group);
		List<string> order = Order.Where(g => g != group).ToList();
		string above = others.LastOrDefault(g => Seen[g].Box.Center.Y < y);
		int at;
		if (above != null)
		{
			at = order.IndexOf(above) + 1;
		}
		else if (others.Count > 0)
		{
			at = order.IndexOf(others[0]);
		}
		else
		{
			return;
		}
		order.Insert(at, group);
		if (order.SequenceEqual(Order))
		{
			return;
		}
		_order = order;
		try
		{
			ClientSettings.Store.Put(StoreKey, order);
			ClientSettings.Store.Save();
		}
		catch
		{
		}
	}

	public static void Draw(SpriteBatch sb, int type, CalculatedStyle box)
	{
		string group = Group(type);
		if (!_moving || _pressed != group || !Main.mouseLeft)
		{
			return;
		}
		Texture2D pixel = TextureAssets.MagicPixel.Value;
		float y = MouseY;
		List<string> others = Visible(group);
		string above = others.LastOrDefault(g => Seen[g].Box.Center.Y < y);
		int lineY;
		if (above != null)
		{
			lineY = Seen[above].Box.Bottom + 2;
		}
		else if (others.Count > 0)
		{
			lineY = Seen[others[0]].Box.Top - 3;
		}
		else
		{
			return;
		}
		sb.Draw(pixel, new Rectangle((int)box.X, lineY, (int)box.Width, 2), new Color(255, 240, 20));
		sb.Draw(pixel, new Rectangle((int)box.X, (int)(y - box.Height / 2f), (int)box.Width, (int)box.Height), new Color(255, 240, 20) * 0.18f);
	}
}
