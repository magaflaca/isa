using System;
using System.Threading;
using System.Threading.Tasks;
using Terraria;
using Terraria.ID;
using IsaClient.Core;

namespace IsaClient.Networking;

/// <summary>What the server is (TShock, server-side characters) and blocking server changes to your player.</summary>
public static class ServerDetection
{
	/// <summary>MessageBuffer: .blockssc. Answers the server's change with your own data and drops it.</summary>
	public static bool BlockServerChange(int playerIndex, string what, Action resend)
	{
		if (!BlockServerControl || !Main.ServerSideCharacter || Main.netMode != 1 || playerIndex != Main.myPlayer)
		{
			return false;
		}
		if (NotifyServerModifiedPlayer)
		{
			ClientChat.Notice("Blocked server from modifying your " + what + ".");
		}
		resend?.Invoke();
		return true;
	}

	[Setting("NotifyServerUpdatedPlayer", Remembered = true)]
	public static bool NotifyServerModifiedPlayer;

	[Setting("NotifyConnectingPlayer", Remembered = true)]
	public static bool NotifyPacket4;

	public static bool BlockServerControl;

	public static bool SendingBlockedSSC;

	public static bool DidTShockDisableYou;

	public static int TShockDisableTime = 0;

	public static int AwaitTshockResponseTime = 0;

	public static bool OnTshockServer;

	public static int AwaitingTshockPvpResponseTime = 0;

	[Setting("TShockProbe")]
	public static bool Probe = true;

	private static readonly string[] KnownTShockServers = { "159.195.58.51" };

	public static System.Collections.Generic.IEnumerable<string> BuiltInSkips => KnownTShockServers;

	[Setting("TShockProbeSkip")]
	public static string SkipServers = "";

	public static System.Collections.Generic.List<string> SkipList()
	{
		System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
		foreach (string part in (SkipServers ?? "").Split(new char[3] { '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
		{
			string entry = NormalizeServer(part);
			if (entry.Length > 0 && !list.Exists(e => string.Equals(e, entry, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add(entry);
			}
		}
		return list;
	}

	public static string NormalizeServer(string text)
	{
		string entry = (text ?? "").Trim().ToLowerInvariant();
		if (entry.EndsWith(":7777"))
		{
			entry = entry.Substring(0, entry.Length - 5);
		}
		return entry;
	}

	public static string CurrentServer
	{
		get
		{
			if (Main.netMode != 1)
			{
				return "";
			}
			string host = string.IsNullOrWhiteSpace(Netplay.ServerIPText) ? Netplay.ServerIP?.ToString() : Netplay.ServerIPText;
			if (string.IsNullOrWhiteSpace(host))
			{
				return "";
			}
			return NormalizeServer(host + ":" + Netplay.ListenPort);
		}
	}

	public static bool Matches(string entry)
	{
		if (Main.netMode != 1)
		{
			return false;
		}
		int colon = entry.LastIndexOf(':');
		string host = (colon > 0) ? entry.Substring(0, colon) : entry;
		int port = 7777;
		if (colon > 0 && !int.TryParse(entry.Substring(colon + 1), out port))
		{
			return false;
		}
		if (Netplay.ListenPort != port)
		{
			return false;
		}
		return string.Equals(host, (Netplay.ServerIPText ?? "").Trim(), StringComparison.OrdinalIgnoreCase) || string.Equals(host, Netplay.ServerIP?.ToString(), StringComparison.OrdinalIgnoreCase);
	}

	public static bool SkipsThisServer()
	{
		return SkipList().Exists(Matches);
	}

	public static bool AddSkip(string text)
	{
		string entry = NormalizeServer(text);
		if (entry.Length == 0 || entry.IndexOf(' ') >= 0)
		{
			return false;
		}
		System.Collections.Generic.List<string> list = SkipList();
		if (list.Exists(e => string.Equals(e, entry, StringComparison.OrdinalIgnoreCase)))
		{
			return false;
		}
		list.Add(entry);
		SkipServers = string.Join("\n", list);
		ClientSettings.Save();
		return true;
	}

	public static void RemoveSkip(string entry)
	{
		System.Collections.Generic.List<string> list = SkipList();
		list.RemoveAll(e => string.Equals(e, entry, StringComparison.OrdinalIgnoreCase));
		SkipServers = string.Join("\n", list);
		ClientSettings.Save();
	}

	public static bool KnownTShock()
	{
		string address = Netplay.ServerIP?.ToString();
		return Array.IndexOf(KnownTShockServers, address) >= 0 || Array.IndexOf(KnownTShockServers, Netplay.ServerIPText) >= 0;
	}

	public static async void SendInventoryManually(bool instant = false)
	{
		await Task.Run(delegate
		{
			if (!SendingBlockedSSC)
			{
				SendingBlockedSSC = true;
				if (instant)
				{
					NetMessage.SendData(16, -1, -1, null, Main.myPlayer);
					NetMessage.SendData(42, -1, -1, null, Main.myPlayer);
				}
				NetMessage.SendData(147, -1, -1, null, Main.myPlayer, Main.player[Main.myPlayer].CurrentLoadoutIndex);
				for (int i = 0; i < 59; i++)
				{
					NetMessage.SendData(5, -1, -1, null, Main.myPlayer, PlayerItemSlotID.Inventory0 + i, (int)Main.player[Main.myPlayer].inventory[i].prefix);
					if (!instant)
					{
						Thread.Sleep(40);
					}
				}
				for (int j = 0; j < Main.player[Main.myPlayer].armor.Length; j++)
				{
					NetMessage.SendData(5, -1, -1, null, Main.myPlayer, PlayerItemSlotID.Armor0 + j, (int)Main.player[Main.myPlayer].armor[j].prefix);
					if (!instant)
					{
						Thread.Sleep(40);
					}
				}
				for (int k = 0; k < Main.player[Main.myPlayer].dye.Length; k++)
				{
					NetMessage.SendData(5, -1, -1, null, Main.myPlayer, PlayerItemSlotID.Dye0 + k, (int)Main.player[Main.myPlayer].dye[k].prefix);
					if (!instant)
					{
						Thread.Sleep(40);
					}
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].miscEquips, PlayerItemSlotID.Misc0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].miscDyes, PlayerItemSlotID.MiscDye0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].Loadouts[0].Armor, PlayerItemSlotID.Loadout1_Armor_0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].Loadouts[0].Dye, PlayerItemSlotID.Loadout1_Dye_0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].Loadouts[1].Armor, PlayerItemSlotID.Loadout2_Armor_0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].Loadouts[1].Dye, PlayerItemSlotID.Loadout2_Dye_0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].Loadouts[2].Armor, PlayerItemSlotID.Loadout3_Armor_0);
				if (!instant)
				{
					Thread.Sleep(40);
				}
				NetMessage.SyncOnePlayer_ItemArray(Main.myPlayer, -1, -1, Main.player[Main.myPlayer].Loadouts[2].Dye, PlayerItemSlotID.Loadout3_Dye_0);
				SendingBlockedSSC = false;
				if (NotifyServerModifiedPlayer)
				{
					ClientChat.Info("Finished resending inventory.");
				}
			}
		});
	}

	public static bool ReceivedServerDamage;

	#region Chat commands

	/// <summary>.notify</summary>
	internal static void NotifyCommand(CommandContext command)
	{
		NotifyServerModifiedPlayer = !NotifyServerModifiedPlayer;
		ClientChat.Info("Messages notifying when server modifies your player " + (NotifyServerModifiedPlayer ? "en" : "dis") + "abled.");
	}

	/// <summary>.detsp</summary>
	internal static void DetectSpyingCommand(CommandContext command)
	{
		NotifyPacket4 = !NotifyPacket4;
		ClientChat.Info("Detecting spying players " + (NotifyPacket4 ? "en" : "dis") + "abled.");
	}

	/// <summary>.blockssc</summary>
	internal static void BlockSscCommand(CommandContext command)
	{
		BlockServerControl = !BlockServerControl;
		ClientChat.Info(BlockServerControl ? "The server can no longer change your character." : "The server can change your character again.");
	}

	/// <summary>.tshock</summary>
	private static bool _reportProbe;

	public static void SendProbe()
	{
		RawPackets.SendModifiedData(147);
		NetMessage.SendData(147, -1, -1, null, Main.myPlayer, Main.LocalPlayer.CurrentLoadoutIndex);
		AwaitTshockResponseTime = 300;
	}

	public static void ReportProbe()
	{
		if (!_reportProbe || AwaitTshockResponseTime > 0)
		{
			return;
		}
		_reportProbe = false;
		if (Main.netMode != 1 || Main.gameMenu)
		{
			return;
		}
		ClientChat.Info(OnTshockServer ? IsaClient.Languages.L10n.T("Server check: TShock answered. You are on a TShock server.") : IsaClient.Languages.L10n.T("Server check: no TShock answer. Vanilla or another server software."));
		if (Main.ServerSideCharacter)
		{
			ClientChat.Info(IsaClient.Languages.L10n.T("The server keeps your character (server-side characters)."));
		}
	}

	internal static void DetectServerCommand(CommandContext command)
	{
		if (Main.netMode != 1 || Main.gameMenu)
		{
			ClientChat.Info(IsaClient.Languages.L10n.T("Join a server first."));
			return;
		}
		if (AwaitTshockResponseTime > 0)
		{
			ClientChat.Info(IsaClient.Languages.L10n.T("Already checking the server..."));
			return;
		}
		bool force = command.ArgumentCount > 0 && command.Parts[1].Equals("force", StringComparison.OrdinalIgnoreCase);
		if (SkipsThisServer() && !force)
		{
			ClientChat.Info(IsaClient.Languages.L10n.T("This server is on your list of servers not to check (Online > Server Check). Use .detectserver force to check anyway."));
			return;
		}
		if (KnownTShock() && !force)
		{
			ClientChat.Info(IsaClient.Languages.L10n.T("This server is known to run TShock, and its anti-cheat stops taking your movement after the check. Use .detectserver force to check anyway."));
			return;
		}
		OnTshockServer = Main.ServerSideCharacter;
		_reportProbe = true;
		SendProbe();
		ClientChat.Info(IsaClient.Languages.L10n.T("Checking the server..."));
	}

	internal static void TshockCommand(CommandContext command)
	{
		ClientChat.Info((OnTshockServer ? IsaClient.Languages.L10n.T("You are on a TShock server.") : IsaClient.Languages.L10n.T("You are not on a TShock server.")) + (DidTShockDisableYou ? IsaClient.Languages.L10n.F(" (disabled for {0} more ticks)", TShockDisableTime) : ""));
	}

	#endregion
}
