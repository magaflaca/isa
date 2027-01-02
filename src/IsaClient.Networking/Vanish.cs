using System;
using System.IO;
using IsaClient.Core;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.Net.Sockets;

namespace IsaClient.Networking;

public static class Vanish
{
	private const int FakeRespawnTimer = 60;

	private const int ResendTicks = 300;

	private const int ReturnTicks = 90;

	private const int LostResendTicks = 60;

	private const int LostTicks = 180;

	private const int LostRetryTicks = 900;

	public static bool Enabled;

	public static bool UseBuff;

	private static ISocket _knownSocket;

	private static ISocket _deadSocket;

	private static int _deadSlot = -1;

	private static ISocket _buffSocket;

	private static int _resendTimer;

	private static bool _sending;

	private static bool _someoneJoined;

	private static Vector2 _returnTo;

	private static int _returnTimer;

	private static Vector2 _sentPosition;

	private static uint _movesSent;

	private static Vector2 _lostAt;

	private static int _lostTimer;

	private static int _lostRetry;

	public static bool Faking => _sending;

	public static bool HiddenAsDead => _deadSocket != null && _deadSocket == Netplay.Connection.Socket && _deadSlot == Main.myPlayer;

	private static bool Hiding => Enabled && Main.netMode == 1;

	private static bool AsDead => Hiding && !UseBuff;

	private static bool ByBuff => Hiding && UseBuff;

	private static bool BuffSent => _buffSocket != null && _buffSocket == Netplay.Connection.Socket;

	internal static void Command(CommandContext command)
	{
		string way = (command.Parts.Length > 1) ? command.Parts[1].ToLowerInvariant() : "";
		if (way == "off" || (way == "" && Enabled) || (way == "buff" && Enabled && UseBuff))
		{
			Enabled = false;
			ClientChat.Info("You are visible again.");
			return;
		}
		if (way != "" && way != "buff")
		{
			ClientChat.Error("Usage: .vanish [buff | off]");
			return;
		}
		Enabled = true;
		UseBuff = way == "buff";
		ClientChat.Info(UseBuff ? "Vanished with the Invisibility buff: others don't see you in the world or on the map." : "Vanished: others have you as dead, so they don't see you in the world or on the map.");
		if (!UseBuff && Main.netMode == 1 && Main.ServerSideCharacter)
		{
			ClientChat.Notice("This server says once that you died. Building may not work until .vanish off.");
		}
	}

	public static void Update()
	{
		if (Main.netMode != 1 || Main.gameMenu || Netplay.Connection.State < 10 || PeekJoin.Active)
		{
			_returnTimer = 0;
			_lostTimer = 0;
			_lostRetry = 0;
			return;
		}
		Player me = Main.LocalPlayer;
		if (_knownSocket != Netplay.Connection.Socket)
		{
			_knownSocket = Netplay.Connection.Socket;
			if (AsDead && Main.ServerSideCharacter)
			{
				Enabled = false;
				ClientChat.Notice("Vanish is off: use .vanish again once you are logged in.");
			}
		}
		ReturnAfterTeleport(me);
		if (me.dead)
		{
			_buffSocket = null;
			return;
		}
		bool lost = IsLost(me);
		if (HiddenAsDead && (!AsDead || lost))
		{
			Show(me);
		}
		else if (AsDead && (!HiddenAsDead || _someoneJoined) && _returnTimer <= 0)
		{
			_someoneJoined = false;
			Hide(me);
		}
		UpdateBuff();
	}

	public static void OnPlayerJoined(int player)
	{
		if (player != Main.myPlayer)
		{
			_someoneJoined = true;
		}
	}

	public static bool DropsPacket(byte type, byte[] buffer, int start, int length)
	{
		if (length < 3 || (type != 14 && length < 4) || buffer[start + 1] != Main.myPlayer)
		{
			return false;
		}
		switch (type)
		{
		case 12:
			return HiddenAsDead;
		case 13:
			if (HiddenAsDead)
			{
				BitsByte state = buffer[start + 3];
				state[6] = Main.LocalPlayer.ghost;
				buffer[start + 3] = state;
			}
			return false;
		case 14:
			return Netplay.Connection.State >= 10;
		case 16:
			return HiddenAsDead && BitConverter.ToInt16(buffer, start + 2) <= 0;
		default:
			return false;
		}
	}

	public static bool SendsNoLife(int player)
	{
		return !_sending && HiddenAsDead && player == Main.myPlayer;
	}

	public static bool HidesItemUse(int player)
	{
		return Hiding && player == Main.myPlayer;
	}

	public static bool Blocks(int msgType, int player)
	{
		if (_sending || Main.netMode != 1 || player != Main.myPlayer)
		{
			return false;
		}
		if (msgType is 12 or 118)
		{
			return HiddenAsDead;
		}
		return msgType is 35 or 41 or 43 or 117 && Hiding;
	}

	public static void BeforeMove(int player)
	{
		if (_sending || Main.netMode != 1 || player != Main.myPlayer)
		{
			return;
		}
		_movesSent++;
		if (HiddenAsDead && Main.ServerSideCharacter)
		{
			SendGhostFirst(Main.LocalPlayer);
		}
	}

	public static int WriteBuff(BinaryWriter writer, int player)
	{
		if (!ByBuff || player != Main.myPlayer)
		{
			return 0;
		}
		writer.Write((ushort)BuffID.Invisibility);
		return 1;
	}

	private static void UpdateBuff()
	{
		if (ByBuff)
		{
			if (!BuffSent || --_resendTimer <= 0)
			{
				SendLook();
				_buffSocket = Netplay.Connection.Socket;
				_resendTimer = ResendTicks;
			}
		}
		else if (BuffSent)
		{
			SendLook();
			_buffSocket = null;
		}
	}

	private static void Hide(Player me)
	{
		if (Main.ServerSideCharacter)
		{
			if (!HiddenAsDead)
			{
				uint moves = _movesSent;
				NetMessage.SendData(13, -1, -1, null, me.whoAmI);
				if (_movesSent == moves)
				{
					return;
				}
				_sentPosition = me.position;
			}
			SendFakeDeath(me);
		}
		else
		{
			SendSpawn(me, FakeRespawnTimer, PlayerSpawnContext.SpawningIntoWorld);
			SendSpawn(me, 0, PlayerSpawnContext.SpawningIntoWorld);
			NetMessage.SendData(13, -1, -1, null, me.whoAmI);
		}
		_deadSocket = Netplay.Connection.Socket;
		_deadSlot = me.whoAmI;
	}

	private static bool IsLost(Player me)
	{
		if (_lostRetry > 0)
		{
			_lostRetry--;
		}
		if (!HiddenAsDead || !Main.ServerSideCharacter || Main.sectionManager.TileLoaded((int)(me.Center.X / 16f), (int)(me.Center.Y / 16f)))
		{
			_lostTimer = 0;
			return false;
		}
		if (_lostTimer++ == 0)
		{
			_lostAt = me.position;
		}
		if (_lostTimer == LostResendTicks)
		{
			GoBack(me, _lostAt);
			uint moves = _movesSent;
			NetMessage.SendData(13, -1, -1, null, me.whoAmI);
			if (_movesSent == moves)
			{
				_lostTimer--;
			}
		}
		if (_lostTimer < LostTicks || _lostRetry > 0)
		{
			return false;
		}
		_lostTimer = 0;
		_lostRetry = LostRetryTicks;
		GoBack(me, _lostAt);
		ClientChat.Notice("The server stopped following you while vanished: showing you for a moment to fix it.");
		return true;
	}

	private static void Show(Player me)
	{
		_returnTo = me.position;
		_returnTimer = Main.ServerSideCharacter ? ReturnTicks : 0;
		_deadSocket = null;
		SendSpawn(me, 0, PlayerSpawnContext.RecallFromItem);
		NetMessage.SendData(16, -1, -1, null, me.whoAmI);
		SendLook();
	}

	private static void SendGhostFirst(Player me)
	{
		Vector2 position = me.position;
		if (_sentPosition == position)
		{
			return;
		}
		bool ghost = me.ghost;
		_sending = true;
		try
		{
			me.ghost = true;
			me.position = _sentPosition;
			NetMessage.SendData(13, -1, -1, null, me.whoAmI);
		}
		finally
		{
			me.position = position;
			me.ghost = ghost;
			_sending = false;
		}
		_sentPosition = position;
	}

	private static void ReturnAfterTeleport(Player me)
	{
		if (_returnTimer <= 0)
		{
			return;
		}
		_returnTimer--;
		if (Vector2.Distance(me.position, _returnTo) < 48f)
		{
			_returnTo = me.position;
			return;
		}
		GoBack(me, _returnTo);
		NetMessage.SendData(13, -1, -1, null, me.whoAmI);
	}

	private static void GoBack(Player me, Vector2 position)
	{
		me.position = position;
		me.velocity = Vector2.Zero;
		me.fallStart = (int)(position.Y / 16f);
	}

	private static void SendLook()
	{
		NetMessage.SendData(50, -1, -1, null, Main.myPlayer);
		NetMessage.SendData(13, -1, -1, null, Main.myPlayer);
	}

	private static void SendFakeDeath(Player me)
	{
		_sending = true;
		try
		{
			NetMessage.SendPlayerDeath(me.whoAmI, PlayerDeathReason.LegacyDefault(), 1000, 0, pvp: false);
		}
		finally
		{
			_sending = false;
		}
	}

	private static void SendSpawn(Player me, int respawnTimer, PlayerSpawnContext context)
	{
		int oldTimer = me.respawnTimer;
		_sending = true;
		try
		{
			me.respawnTimer = respawnTimer;
			NetMessage.SendData(12, -1, -1, null, me.whoAmI, (int)context);
		}
		finally
		{
			me.respawnTimer = oldTimer;
			_sending = false;
		}
	}
}
