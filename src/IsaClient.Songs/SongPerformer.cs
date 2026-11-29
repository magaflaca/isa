using System;
using System.Collections.Generic;
using IsaClient.Core;
using IsaClient.Networking;
using Terraria;

namespace IsaClient.Songs;

public static class SongPerformer
{
	[Setting("SongPerformForAll")]
	public static bool Enabled = true;

	[Setting("SongPerformForPhones")]
	public static bool ForPhones;

	private const int PhoneHighestKey = 6;

	private const double PhonePitchSlope = 0.48;

	private static double _nextSwing;

	private const int CursorSlot = 58;

	private static readonly List<(SongInstrument Instrument, float Value)> _pending = new List<(SongInstrument, float)>();

	private static SongInstrument? _held;

	private static bool _framing;

	public static bool Active => Enabled && Main.netMode == 1 && !Main.gameMenu && Netplay.Connection.IsActive;

	public static bool Holding => _held.HasValue;

	public static void BeginFrame()
	{
		_framing = true;
		_pending.Clear();
	}

	public static void Note(SongInstrument instrument, int key)
	{
		if (!_framing || !Active)
		{
			return;
		}
		_pending.Add((instrument, Sent(instrument, key)));
	}

	public static float Sent(SongInstrument instrument, int key)
	{
		return ForPhones ? PhoneValue(instrument, key) : Instruments.Value(instrument, key);
	}

	public static float PhoneValue(SongInstrument instrument, int key)
	{
		if (!Instruments.Melodic(instrument))
		{
			return Instruments.Value(instrument, key);
		}
		if (key > PhoneHighestKey)
		{
			key -= 12;
		}
		double sent = (Math.Pow(2.0, key / 12.0) - 1.0) / PhonePitchSlope;
		return (float)Math.Max(-1.0, Math.Min(1.0, sent));
	}

	public static void EndFrame()
	{
		_framing = false;
		if (_pending.Count == 0 || !Active)
		{
			return;
		}
		try
		{
			Player me = Main.LocalPlayer;
			_pending.Sort((a, b) => a.Instrument.CompareTo(b.Instrument));
			bool aimed = false;
			foreach ((SongInstrument instrument, float value) in _pending)
			{
				if (_held != instrument)
				{
					RawPackets.SendModifiedData(5, -1, -1, null, Main.myPlayer, CursorSlot, 0f, Instruments.Item(instrument));
					_held = instrument;
				}
				if (!aimed)
				{
					IsaClient.Movement.TeleportTools.FakeNetMessage13(me.position, CursorSlot);
					aimed = true;
				}
				NetMessage.SendData(58, -1, -1, null, Main.myPlayer, Math.Max(-1f, Math.Min(1f, value)));
			}
			Swing(me);
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
		finally
		{
			_pending.Clear();
		}
	}

	private static void Swing(Player me)
	{
		double now = Main.GlobalTimeWrappedHourly;
		if (now < _nextSwing && now > _nextSwing - 5.0)
		{
			return;
		}
		_nextSwing = now + 0.2;
		if (me.itemAnimation > 0)
		{
			return;
		}
		float rotation = me.itemRotation;
		int animation = me.itemAnimation;
		int max = me.itemAnimationMax;
		try
		{
			me.itemRotation = 0f;
			me.itemAnimation = 12;
			me.itemAnimationMax = 12;
			NetMessage.SendData(41, -1, -1, null, Main.myPlayer);
		}
		finally
		{
			me.itemRotation = rotation;
			me.itemAnimation = animation;
			me.itemAnimationMax = max;
		}
	}

	public static void Release()
	{
		if (!_held.HasValue)
		{
			return;
		}
		_held = null;
		if (Main.netMode != 1 || Main.gameMenu || !Netplay.Connection.IsActive)
		{
			return;
		}
		try
		{
			Item cursor = Main.LocalPlayer.inventory[CursorSlot];
			NetMessage.SendData(5, -1, -1, null, Main.myPlayer, CursorSlot, cursor?.prefix ?? 0);
			NetMessage.SendData(13, -1, -1, null, Main.myPlayer);
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	public static void OnLeaveWorld()
	{
		_held = null;
	}
}
