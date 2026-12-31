using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using IsaClient.Community;
using IsaClient.Core;

namespace IsaClient.Networking;

/// <summary>Finds players hidden by vanish on the server.</summary>
public static class VanishDetection
{
	/// <summary>"Track Players": other players are shown on the map/overlay regardless of PvP or teams.</summary>
	public static bool CanSeePlayer(Player other)
	{
		return PlayerListPanel.PlayerTracker;
	}

	/// <summary>
	/// Hooked at the start of MessageBuffer.GetData on the client, before the packet is applied.
	/// Detects packets from inactive (vanished) players and reports server-side changes to the local player.
	/// </summary>
	public static void OnClientPacket(byte type, byte[] buffer, int start, int length)
	{
		if (Main.netMode != 1 || (!Searching && !ServerDetection.NotifyServerModifiedPlayer) || Main.gameMenu)
		{
			return;
		}
		try
		{
			using MemoryStream stream = new MemoryStream(buffer, start + 1, Math.Max(0, length - 1), writable: false);
			using BinaryReader reader = new BinaryReader(stream);
			int playerIndex;
			if (type is 22 or 27)
			{
				ReadOwnedThing(type, reader, stream.Length);
				return;
			}
			if (type == 65)
			{
				BitsByte flags = reader.ReadByte();
				int teleportType = (flags[0] ? 1 : 0) + (flags[1] ? 2 : 0);
				playerIndex = reader.ReadInt16();
				if (teleportType != 1 && playerIndex >= 0 && playerIndex < 256)
				{
					Vector2 target = reader.ReadVector2();
					DetectInactivePlayer(playerIndex, "TeleportEntity", target);
					if (playerIndex == Main.myPlayer && ServerDetection.NotifyServerModifiedPlayer)
					{
						ClientChat.Info("Server teleported you to X: " + target.X / 16f + ", Y: " + target.Y / 16f);
					}
				}
				return;
			}
			if (stream.Length < 1)
			{
				return;
			}
			if (!NetDebug.PlayerPacketNames.TryGetValue(type, out var packetName))
			{
				if (!OtherPlayerPackets.TryGetValue(type, out packetName))
				{
					return;
				}
				DetectInactivePlayer(reader.ReadByte(), packetName);
				return;
			}
			playerIndex = reader.ReadByte();
			DetectInactivePlayer(playerIndex, packetName, exact: type == 13);
			if (playerIndex != Main.myPlayer || !ServerDetection.NotifyServerModifiedPlayer)
			{
				return;
			}
			switch (type)
			{
			case 12:
				ClientChat.Info("Server spawned your player.");
				break;
			case 16:
				if (Main.ServerSideCharacter)
				{
					int life = reader.ReadInt16();
					int lifeMax = reader.ReadInt16();
					ClientChat.Info("Server modified your HP. (" + life + "/" + lifeMax + ")");
				}
				break;
			case 35:
				ClientChat.Info("Server healed your player for " + reader.ReadInt16() + " HP.");
				break;
			case 42:
				if (Main.ServerSideCharacter)
				{
					int mana = reader.ReadInt16();
					int manaMax = reader.ReadInt16();
					ClientChat.Info("Server modified your mana. (" + mana + "/" + manaMax + ")");
				}
				break;
			case 45:
				ClientChat.Info("Server changed your team.");
				break;
			case 66:
				ClientChat.Info("Server healed your HP for " + reader.ReadInt16() + " HP.");
				break;
			case 117:
				ServerDetection.ReceivedServerDamage = true;
				break;
			case 118:
				ClientChat.Info("Server killed you.");
				break;
			}
		}
		catch
		{
		}
	}

	private const int SilenceTicks = 3600;

	private const int LeavingTicks = 120;

	private const int ExactTicks = 180;

	private const int FollowTicks = 300;

	private const int RescanTicks = 3600;

	private const int ProbesPerTick = 16;

	private const int AnswerTicks = 300;

	[Setting("FollowVanishedPlayers")]
	public static bool Follow;

	public static int AwaitingVanishResponseTime;

	private static readonly Dictionary<byte, string> OtherPlayerPackets = new Dictionary<byte, string>
	{
		{ 30, "TogglePVP" },
		{ 80, "SyncPlayerChestIndex" },
		{ 96, "TeleportPlayerThroughPortal" },
		{ 99, "MinionRestTargetUpdate" },
		{ 115, "MinionAttackTargetUpdate" },
		{ 134, "UpdatePlayerLuckFactors" },
		{ 142, "SyncProjectileTrackers" },
		{ 147, "SyncLoadout" }
	};

	private static readonly bool[] _vanished = new bool[256];

	private static readonly bool[] _announced = new bool[256];

	private static readonly bool[] _answers = new bool[256];

	private static readonly uint[] _lastSign = new uint[256];

	private static readonly uint[] _lastExact = new uint[256];

	private static readonly uint[] _leftAt = new uint[256];

	private static readonly uint[] _probedAt = new uint[256];

	private static readonly Queue<int> _probes = new Queue<int>();

	private static int _followTimer;

	private static int _rescanTimer;

	private static bool Searching => ServerDetection.NotifyPacket4 || Follow || AwaitingVanishResponseTime > 0;

	public static bool IsVanished(Player player)
	{
		return player.whoAmI >= 0 && player.whoAmI < 255 && _vanished[player.whoAmI] && player.active;
	}

	private static uint Now => Main.GameUpdateCount;

	private static void ReadOwnedThing(byte type, BinaryReader reader, long length)
	{
		if (Compat1456.Active)
		{
			return;
		}
		if (type == 22)
		{
			if (length < 14)
			{
				return;
			}
			reader.ReadInt16();
			int holder = reader.ReadByte();
			reader.BaseStream.Position = length - 8;
			DetectInactivePlayer(holder, "an item saved for them", reader.ReadVector2());
			return;
		}
		if (length < 22)
		{
			return;
		}
		ProjectileKey key = (ProjectileKey)reader.ReadInt32();
		Vector2 position = reader.ReadVector2();
		reader.ReadVector2();
		int projectile = reader.ReadInt16();
		bool near = !key.TryGetActive(out _) || (projectile > 0 && projectile < Main.projPet.Length && Main.projPet[projectile]);
		DetectInactivePlayer(key.Spawner, "projectile", near ? position : (Vector2?)null);
	}

	private static void DetectInactivePlayer(int playerIndex, string packetName, Vector2? position = null, bool exact = false)
	{
		if (!Searching || playerIndex < 0 || playerIndex > 255 || playerIndex == Main.myPlayer)
		{
			return;
		}
		if (playerIndex == 255)
		{
			if (packetName != "projectile" && position == null)
			{
				ClientChat.Notice("Recieved " + packetName + " packet from the server's player (slot 255)! The server is messing with you!");
			}
			return;
		}
		Player player = Main.player[playerIndex];
		if (player.active && !_vanished[playerIndex])
		{
			return;
		}
		if (_joining[playerIndex])
		{
			Syncing(playerIndex, packetName);
			return;
		}
		if (_inWorld < 180 || (_leftAt[playerIndex] != 0 && Now - _leftAt[playerIndex] < LeavingTicks && !exact))
		{
			return;
		}
		if (!player.active)
		{
			player.active = true;
			player.dead = false;
			player.velocity = Vector2.Zero;
		}
		player.wasDetectedInVanish = true;
		_vanished[playerIndex] = true;
		_lastSign[playerIndex] = Now;
		if (_probedAt[playerIndex] != 0 && Now - _probedAt[playerIndex] < AnswerTicks && (exact || packetName == "PlayerLifeMana"))
		{
			_answers[playerIndex] = true;
		}
		if (exact)
		{
			_lastExact[playerIndex] = Now;
		}
		else if (position.HasValue && (_lastExact[playerIndex] == 0 || Now - _lastExact[playerIndex] > ExactTicks))
		{
			player.Center = position.Value;
			player.velocity = Vector2.Zero;
		}
		if (!_announced[playerIndex])
		{
			_announced[playerIndex] = true;
			ClientChat.Notice("Vanished player: " + NameOf(playerIndex) + " (ID:" + playerIndex + "), seen by " + packetName + ".");
		}
	}

	private static string NameOf(int slot)
	{
		string name = Main.player[slot].name;
		return string.IsNullOrEmpty(name) ? "unknown name" : name;
	}

	private static void Forget(int slot)
	{
		_vanished[slot] = false;
		_answers[slot] = false;
		_lastExact[slot] = 0;
		_probedAt[slot] = 0;
	}

	internal static void FindVanishedPlayers()
	{
		if (Main.netMode != 1)
		{
			ClientChat.Error("You can only do this in an online game.");
			return;
		}
		ClientChat.Info("Detecting vanished players...");
		if (Main.LocalPlayer.hostile)
		{
			ClientChat.Notice("With your PvP on nobody is asked for (it could really hit them): only what the server lets through is used.");
		}
		Array.Clear(_announced, 0, _announced.Length);
		QueueScan();
		AwaitingVanishResponseTime = 600;
	}

	private static void QueueScan()
	{
		_probes.Clear();
		for (int i = 0; i < 255; i++)
		{
			if (i != Main.myPlayer && !_joining[i] && (!Main.player[i].active || _vanished[i]))
			{
				_probes.Enqueue(i);
			}
		}
	}

	private static void SendProbes()
	{
		if (Main.LocalPlayer.hostile)
		{
			_probes.Clear();
			return;
		}
		PlayerDeathReason reason = PlayerDeathReason.ByPlayer(255);
		for (int i = 0; i < ProbesPerTick && _probes.Count > 0; i++)
		{
			int slot = _probes.Dequeue();
			if (Main.player[slot].active && !_vanished[slot])
			{
				continue;
			}
			_probedAt[slot] = Now;
			NetMessage.SendPlayerHurt(slot, reason, 1, -1, critical: true, pvp: true, -1);
		}
	}

	private static void UpdateFollowed()
	{
		for (int i = 0; i < 255; i++)
		{
			if (_vanished[i] && Now - _lastSign[i] > SilenceTicks)
			{
				Forget(i);
				Main.player[i].active = false;
				Main.player[i].wasDetectedInVanish = false;
			}
		}
		if (!Follow)
		{
			return;
		}
		if (--_rescanTimer <= 0)
		{
			_rescanTimer = RescanTicks;
			_followTimer = FollowTicks;
			QueueScan();
		}
		else if (--_followTimer <= 0)
		{
			_followTimer = FollowTicks;
			for (int i = 0; i < 255; i++)
			{
				if (_vanished[i] && _answers[i])
				{
					_probes.Enqueue(i);
				}
			}
		}
	}

	#region Joining

	/// <summary>The vanilla join line's color.</summary>
	private static readonly Color JoinColor = new Color(255, 240, 20);

	/// <summary>When each slot started connecting (Stopwatch ticks).</summary>
	private static readonly long[] _joinStart = new long[256];

	/// <summary>
	/// Who is connecting right now, by slot. Kept here, not on the player: the game puts a new player object in the
	/// slot when the player becomes active, which would forget it.
	/// </summary>
	private static readonly bool[] _joining = new bool[256];

	/// <summary>Also say what they sync and how long it took (off: only "is joining").</summary>
	[Setting("JoinNotifyDetails")]
	public static bool Detailed = true;

	/// <summary>What each connecting player was already said to be syncing (bits).</summary>
	private static readonly int[] _synced = new int[256];

	/// <summary>Ticks since you entered the world: the players already there when you join aren't announced.</summary>
	private static int _inWorld;

	private static bool Announce => ServerDetection.NotifyPacket4 && _inWorld > 180;

	private static void Line(Player player, string what)
	{
		Main.NewText("Player " + player.name + " " + what + " (ID:" + player.whoAmI + ")", JoinColor);
	}

	/// <summary>A connecting player's data: "is syncing life", once each.</summary>
	private static void Syncing(int index, string packetName)
	{
		int bit;
		string what;
		switch (packetName)
		{
		case "PlayerLifeMana":
			bit = 1;
			what = "life";
			break;
		case "PlayerBuffs":
			bit = 2;
			what = "buffs";
			break;
		case "SyncEquipment":
			bit = 4;
			what = "items";
			break;
		case "PlayerMana":
			bit = 8;
			what = "mana";
			break;
		default:
			return;
		}
		if ((_synced[index] & bit) != 0)
		{
			return;
		}
		_synced[index] |= bit;
		if (Announce && Detailed)
		{
			Line(Main.player[index], "is syncing " + what);
		}
	}

	#endregion

	/// <summary>Entering a world: nobody is connecting yet, and the ones already here aren't announced.</summary>
	public static void ResetJoins()
	{
		_inWorld = 0;
		for (int i = 0; i < 256; i++)
		{
			Main.player[i].joining = false;
			_joining[i] = false;
			_synced[i] = 0;
			_announced[i] = false;
			_leftAt[i] = 0;
			Forget(i);
		}
		_probes.Clear();
		AwaitingVanishResponseTime = 0;
		_rescanTimer = FollowTicks;
	}

	internal static void UpdateVanishSearch()
	{
		_inWorld = Main.gameMenu ? 0 : Math.Min(_inWorld + 1, 100000);
		if (Main.netMode != 1 || Main.gameMenu)
		{
			return;
		}
		SendProbes();
		UpdateFollowed();
		if (AwaitingVanishResponseTime > 0 && Netplay.Connection.TimeOutTimer < 40 && --AwaitingVanishResponseTime == 0)
		{
			string[] found = Enumerable.Range(0, 255).Where(i => _vanished[i]).Select(NameOf).ToArray();
			ClientChat.Info((found.Length > 0) ? ("Vanished: " + string.Join(", ", found) + ".") : "Did not detect any vanished players. Some servers hide them completely.");
		}
	}

	/// <summary>Hooked in MessageBuffer case 4 (SyncPlayer) on the client, after the name was read.</summary>
	public static void OnSyncPlayerReceived(Player player)
	{
		if (Main.netMode != 1 || player.whoAmI == Main.myPlayer)
		{
			return;
		}
		if (player.whoAmI == 255)
		{
			if (!player.active && ServerDetection.NotifyPacket4)
			{
				ClientChat.Notice("Recieved SyncPlayer packet from the server's player (slot 255)! The server is messing with you!");
			}
			return;
		}
		// Only someone connecting after you're in (the players already here are sent the same way while you join).
		if (!player.active && !_joining[player.whoAmI] && _inWorld > 180)
		{
			_joining[player.whoAmI] = true;
			_announced[player.whoAmI] = false;
			player.joining = true;
			player.spawned = false;
			_joinStart[player.whoAmI] = System.Diagnostics.Stopwatch.GetTimestamp();
			_synced[player.whoAmI] = 0;
			if (Announce)
			{
				Line(player, "is joining");
			}
		}
		else if (_joining[player.whoAmI] && !player.active)
		{
			player.playerSyncsWhileNotActive++;
		}
		// Still hidden long after a normal connection would have finished: likely vanished.
		long since = (System.Diagnostics.Stopwatch.GetTimestamp() - _joinStart[player.whoAmI]) / System.Diagnostics.Stopwatch.Frequency;
		if (ServerDetection.NotifyPacket4 && player.playerSyncsWhileNotActive > 1 && since > 15 && !player.wasDetectedInVanish && _joining[player.whoAmI] && !player.active && !player.spawned)
		{
			ClientChat.Notice(player.name + " sent multiple SyncPlayer packets, but hasn't spawned yet!");
			player.wasDetectedInVanish = true;
		}
	}

	/// <summary>Hooked in MessageBuffer case 12 (PlayerSpawn).</summary>
	public static void OnPlayerSpawnReceived(Player player)
	{
		if (player.whoAmI >= 0 && player.whoAmI < 255 && _joining[player.whoAmI] && Announce && Detailed)
		{
			long ms = (System.Diagnostics.Stopwatch.GetTimestamp() - _joinStart[player.whoAmI]) * 1000 / System.Diagnostics.Stopwatch.Frequency;
			Line(player, "completed connection in " + ms + " ms");
		}
		player.spawned = true;
		player.joining = false;
		if (player.whoAmI >= 0 && player.whoAmI < 256)
		{
			_joining[player.whoAmI] = false;
		}
	}

	/// <summary>Hooked in MessageBuffer case 14 when a player is set inactive.</summary>
	public static void OnPlayerDeactivated(int playerIndex)
	{
		Player player = Main.player[playerIndex];
		if (_joining[playerIndex] && Announce)
		{
			Line(player, "stopped connecting");
		}
		player.wasDetectedInVanish = false;
		Forget(playerIndex);
		_leftAt[playerIndex] = Math.Max(1u, Now);
		player.playerSyncsWhileNotActive = 0;
		player.isProjectileSpammer = false;
		player.spammedProjectileCount = 0;
		player.blockProjectileRecieveTime = 0;
		player.isSoundSpammer = false;
		player.spammedSoundCount = 0;
		player.blockSoundRecieveTime = 0;
		player.isParticleSpammer = false;
		player.spammedParticleCount = 0;
		player.blockParticleRecieveTime = 0;
		player.isNebulaSpammer = false;
		player.spammedNebulaCount = 0;
		player.blockNebulaRecieveTime = 0;
		player.joining = false;
		_joining[playerIndex] = false;
		if (Spectate.SpectatePlayerTarget == playerIndex)
		{
			Spectate.SpectatePlayerTarget = -1;
			Spectate.ShowSpectatedInventory = false;
		}
	}

	#region Chat commands

	/// <summary>.findvanish / .detvanish</summary>
	internal static void FindVanishCommand(CommandContext command)
	{
		string way = (command.Parts.Length > 1) ? command.Parts[1].ToLowerInvariant() : "";
		if (way == "follow")
		{
			Follow = !Follow;
			_rescanTimer = 0;
			ClientSettings.Save();
			ClientChat.Info(Follow ? "Vanished players are followed: what the server lets through, and asking for them every few seconds." : "Vanished players are no longer followed.");
			return;
		}
		if (way != "")
		{
			ClientChat.Error("Usage: .findvanish [follow]");
			return;
		}
		FindVanishedPlayers();
	}

	#endregion
}
