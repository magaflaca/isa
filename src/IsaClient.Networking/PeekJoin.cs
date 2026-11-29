using System;
using System.IO;
using IsaClient.Core;
using Terraria;
using Terraria.Net.Sockets;

namespace IsaClient.Networking;

/// <summary>
/// Peek: joins a server without spawning on it (the eye button of a server in the multiplayer lobby). The join runs as
/// usual and the game enters the world, but the spawn packet (12) and every packet the server only takes from spawned
/// players are never sent, so the server keeps the connection half done: no join message, not in /who, and nothing done
/// here reaches it. What arrives is what a server sends before the spawn: the map around the spawn, the NPCs and items
/// as they were at the join, live liquid, bestiary and item owner updates, messages sent to this player and, on TShock
/// with chat above heads, the players' chat. More of the map: PeekMap.
/// </summary>
public static class PeekJoin
{
	public const string ButtonLabel = "Peek (join without spawning)";

	public const string OnlyWhilePeeking = "Only while peeking: join with the eye button in the server list.";

	private const byte SpawnPacket = 12;

	private const int KeepAliveTicks = 60 * 30;

	private static string _requestedServer;

	private static bool _peeking;

	private static int _keepAliveTimer;

	/// <summary>Packets kept from the server since the connection started.</summary>
	public static int DroppedPackets { get; private set; }

	public static bool Active => _peeking && Main.netMode == 1;

	/// <summary>Called before joining: the coming connection to that server peeks or joins normally.</summary>
	public static void Request(bool peek, string address, int port)
	{
		_requestedServer = peek ? ServerKey(address, port) : null;
	}

	public static void OnConnectionStarting()
	{
		_peeking = _requestedServer != null && _requestedServer == ServerKey(Main.getIP, Netplay.ListenPort);
		_requestedServer = null;
		DroppedPackets = 0;
		_keepAliveTimer = 0;
	}

	/// <summary>
	/// After the local spawn (packet 49). The game enters the world when the server answers the spawn with packet 129,
	/// which never comes while peeking, so it is done here.
	/// </summary>
	public static void AfterLocalSpawn()
	{
		if (!Active)
		{
			return;
		}
		Main.FixUIScale();
		Main.TrySetPreparationState(Main.WorldPreparationState.ProcessingData);
	}

	public static void OnEnterWorld()
	{
		if (!Active)
		{
			return;
		}
		ClientChat.Notice("Peeking: the server hasn't spawned you. Nobody sees you join and nothing you do is sent.");
		ClientChat.Notice("You get the map around the spawn, the NPCs and items as they were, and the chat that reaches unspawned players.");
		ClientChat.Notice("Commands: " + PeekMap.Commands);
	}

	/// <summary>Chat typed while peeking stays here.</summary>
	public static bool BlockChat(string text)
	{
		if (!Active)
		{
			return false;
		}
		ClientChat.Error("Not sent, you are peeking (.peektalk sends it through a bot): " + text);
		return true;
	}

	public static void Update()
	{
		if (!Active)
		{
			return;
		}
		if (++_keepAliveTimer >= KeepAliveTicks)
		{
			_keepAliveTimer = 0;
			NetMessage.SendData(16, -1, -1, null, Main.myPlayer);
		}
	}

	/// <summary>
	/// The game's sockets call this before sending. While peeking, the packets of the game connection the server would
	/// kick an unspawned player for are taken out. False when nothing is left to send.
	/// </summary>
	public static bool FilterOutgoing(ISocket socket, ref byte[] data, ref int offset, ref int size)
	{
		if (!_peeking || socket != Netplay.Connection.Socket)
		{
			return true;
		}
		int end = offset + size;
		MemoryStream kept = null;
		int position = offset;
		while (position + 3 <= end)
		{
			int length = BitConverter.ToUInt16(data, position);
			if (length < 3 || position + length > end)
			{
				break;
			}
			if (ServerTakesBeforeSpawn(data[position + 2]))
			{
				kept?.Write(data, position, length);
			}
			else
			{
				if (kept == null)
				{
					kept = new MemoryStream(size);
					kept.Write(data, offset, position - offset);
				}
				DroppedPackets++;
			}
			position += length;
		}
		if (kept == null)
		{
			return true;
		}
		kept.Write(data, position, end - position);
		data = kept.ToArray();
		offset = 0;
		size = data.Length;
		return size > 0;
	}

	/// <summary>What a server takes from a player that hasn't spawned (MessageBuffer.GetData on the server), minus the spawn.</summary>
	private static bool ServerTakesBeforeSpawn(byte type)
	{
		if (type == SpawnPacket)
		{
			return false;
		}
		return type < SpawnPacket || type is 16 or 38 or 42 or 50 or 68 or 93 or 147 or 161 or 164;
	}

	private static string ServerKey(string address, int port)
	{
		return address + ":" + port;
	}
}
