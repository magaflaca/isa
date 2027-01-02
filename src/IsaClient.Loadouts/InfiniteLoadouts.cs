using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using IsaClient.Core;
using IsaClient.Gameplay;
using IsaClient.Networking;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent.Drawing;
using Terraria.ID;
using Terraria.UI;

namespace IsaClient.Loadouts;

public static partial class InfiniteLoadouts
{
	public const int ColorIndex = 3;

	private const int SlotsOfACharacter = 10;

	private const uint Quiet = 90;

	private const uint NoCharacterSent = 600;

	public static readonly object Gate = new object();

	[Setting("InfiniteLoadouts")]
	public static bool Enabled = true;

	private static ServerLoadouts _server;

	private static uint _joined;

	private static uint _lastSlot;

	private static int _slots;

	private static bool _ready;

	private static string _saved;

	public static bool OnServerCharacter => Main.netMode == 1 && Main.ServerSideCharacter;

	private static LoadoutBag Bag => Main.LocalPlayer.isaLoadouts ??= new LoadoutBag();

	private static LoadoutSet Active => OnServerCharacter ? Server().Set : Bag.Own;

	public static bool IsWorn => !CharacterPresets.Wearing && Active.Worn >= 0;

	private static ServerLoadouts Server()
	{
		LoadoutBag bag = Bag;
		if (_server != null && bag.Servers.Contains(_server))
		{
			return _server;
		}
		string address = (Netplay.ServerIPText + ":" + Netplay.ListenPort).ToLowerInvariant();
		Guid world = Main.ActiveWorldFileData.UniqueId;
		_server = bag.Servers.Find(s => s.Worlds.Contains(world)) ?? bag.Servers.Find(s => s.Address == address);
		if (_server == null)
		{
			_server = new ServerLoadouts();
			bag.Servers.Add(_server);
		}
		_server.Address = address;
		if (world != Guid.Empty)
		{
			_server.Worlds.Add(world);
		}
		return _server;
	}

	public static LoadoutSet CopyOfServerSet()
	{
		LoadoutSet from = Server().Set;
		LoadoutSet copy = new LoadoutSet { Worn = from.Worn };
		copy.Extras.AddRange(from.Extras.Select(LoadoutItems.Copy));
		return copy;
	}

	public static LoadoutBag ServerBackup()
	{
		return new LoadoutBag { Own = CopyOfServerSet() };
	}

	public static void FollowLocal(Player local)
	{
		lock (Gate)
		{
			LoadoutSet from = local.isaLoadouts?.Own ?? new LoadoutSet();
			LoadoutSet to = new LoadoutSet { Worn = from.Worn };
			to.Extras.AddRange(from.Extras.Select(LoadoutItems.Copy));
			Server().Set = to;
		}
		SaveServer();
	}

	public static void OnConnectionStarting()
	{
		_server = null;
		_joined = Main.GameUpdateCount;
		_lastSlot = 0;
		_slots = 0;
		_ready = false;
		_saved = null;
	}

	public static void OnServerSlot()
	{
		_slots++;
		_lastSlot = Main.GameUpdateCount;
	}

	public static void Update()
	{
		if (Main.gameMenu || !OnServerCharacter || CharacterPresets.Wearing)
		{
			return;
		}
		if (_slots > 0 && Main.GameUpdateCount - _lastSlot > Quiet)
		{
			bool character = _slots >= SlotsOfACharacter;
			_slots = 0;
			if (character)
			{
				Reconcile();
			}
		}
		if (!_ready && _slots == 0 && Main.GameUpdateCount - _joined > NoCharacterSent)
		{
			Reconcile();
		}
		if (_ready && _slots == 0 && Main.GameUpdateCount % 60 == 0 && Active.Worn >= 0 && Signature() != _saved)
		{
			SaveServer();
		}
	}

	private static string Signature()
	{
		StringBuilder text = new StringBuilder();
		foreach (Item item in LoadoutItems.All(LoadoutItems.WornBy(Main.LocalPlayer)))
		{
			text.Append(item.type).Append(':').Append(item.prefix).Append(':').Append(item.stack).Append(item.favorited ? "* " : " ");
		}
		return text.ToString();
	}

	private static void Reconcile()
	{
		Player player = Main.LocalPlayer;
		LoadoutSet set = Active;
		lock (Gate)
		{
			EquipmentLoadout worn = LoadoutItems.WornBy(player);
			EquipmentLoadout copy = set.WornCopy;
			if (set.Worn >= 0 && copy != null && LoadoutItems.Any(copy) && !LoadoutItems.MostlyWorn(copy, worn))
			{
				set.Extras[set.Worn] = LoadoutItems.Without(copy, Carried(player));
				set.Returned.Add(set.Extras[set.Worn]);
				set.Worn = -1;
			}
			if (set.Worn < 0)
			{
				bool hidden = LoadoutItems.Any(player.Loadouts[player.CurrentLoadoutIndex]);
				int same = set.Extras.FindIndex(e => (hidden || set.Returned.Contains(e)) && LoadoutItems.AllWorn(e, worn));
				if (same >= 0)
				{
					set.Returned.Remove(set.Extras[same]);
					set.Extras[same] = new EquipmentLoadout();
					set.Worn = same;
				}
				Adopt(set, player);
			}
			set.Prune();
		}
		_ready = true;
		SaveServer();
	}

	private static IEnumerable<Item> Carried(Player player)
	{
		return new[] { player.inventory, player.miscEquips, player.miscDyes, player.bank.item, player.bank2.item, player.bank3.item, player.bank4.item, new[] { player.trashItem } }.SelectMany(items => items).Where(i => i != null);
	}

	public static void Adopt(LoadoutSet set, Player player)
	{
		if (set.Worn < 0 && LoadoutItems.Any(player.Loadouts[player.CurrentLoadoutIndex]))
		{
			set.Extras.Add(new EquipmentLoadout());
			set.Worn = set.Extras.Count - 1;
		}
	}

	private static void SaveServer()
	{
		if (!OnServerCharacter)
		{
			return;
		}
		_saved = Signature();
		LoadoutBag bag = Bag;
		LoadoutSet set = Active;
		lock (Gate)
		{
			set.WornCopy = (set.Worn >= 0) ? LoadoutItems.Copy(LoadoutItems.WornBy(Main.LocalPlayer)) : null;
		}
		try
		{
			LoadoutFile.SaveServerLoadouts(Main.ActivePlayerFileData, bag);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static string WhyNot()
	{
		if (CharacterPresets.Wearing)
		{
			return "Take off the character you are wearing first";
		}
		if (OnServerCharacter && (!_ready || _slots > 0))
		{
			return "The server is still sending your character";
		}
		return null;
	}

	private static bool CanSwap(Player player)
	{
		return !player.UsingOrReusingItem && !player.CCed && !player.dead;
	}

	private static void Put(LoadoutSet set, Player player, int to)
	{
		lock (Gate)
		{
			Stored(set, player).Swap(player);
			set.Worn = to;
			if (to >= 0)
			{
				set.Returned.Remove(set.Extras[to]);
			}
			Stored(set, player).Swap(player);
			set.Prune();
		}
	}

	private static EquipmentLoadout Stored(LoadoutSet set, Player player)
	{
		return (set.Worn >= 0) ? set.Extras[set.Worn] : player.Loadouts[player.CurrentLoadoutIndex];
	}

	private static void Wear(int index)
	{
		Player player = Main.LocalPlayer;
		LoadoutSet set = Active;
		if (WhyNot() != null || ServerModes.CheatsBlocked || !CanSwap(player) || index == set.Worn || index < 0 || index >= set.Extras.Count)
		{
			return;
		}
		Put(set, player, index);
		Tell(player);
		Show(player, ColorIndex);
		SaveServer();
	}

	private static void WearNew()
	{
		LoadoutSet set = Active;
		if (WhyNot() != null || ServerModes.CheatsBlocked || !CanSwap(Main.LocalPlayer))
		{
			return;
		}
		set.Extras.Add(new EquipmentLoadout());
		Wear(set.Extras.Count - 1);
	}

	public static bool TakesOver(Player player, int loadoutIndex)
	{
		if (player.whoAmI != Main.myPlayer || Main.gameMenu || CharacterPresets.Wearing || (OnServerCharacter && !_ready))
		{
			return false;
		}
		LoadoutSet set = Active;
		if (set.Worn < 0)
		{
			return false;
		}
		if (loadoutIndex < 0 || loadoutIndex >= player.Loadouts.Length || _slots > 0 || !CanSwap(player))
		{
			return true;
		}
		Put(set, player, -1);
		Tell(player);
		if (loadoutIndex == player.CurrentLoadoutIndex)
		{
			Show(player, loadoutIndex);
		}
		else
		{
			player.TrySwitchingLoadout(loadoutIndex);
		}
		SaveServer();
		return true;
	}

	private static void Tell(Player player)
	{
		if (Main.netMode != 1)
		{
			return;
		}
		Main.IsaSyncMyPlayer();
		NetMessage.SendData(4, -1, -1, null, player.whoAmI);
		player.IsaRememberSentLoadouts();
	}

	private static void Show(Player player, int color)
	{
		Main.mouseLeftRelease = false;
		ItemSlot.RecordLoadoutChange();
		SoundEngine.PlaySound(12);
		ParticleOrchestrator.RequestParticleSpawn(clientOnly: false, ParticleOrchestraType.LoadoutChange, new ParticleOrchestraSettings
		{
			PositionInWorld = player.Center,
			UniqueInfoPiece = color
		}, player.whoAmI);
	}

	public static void DropItems(Player player, IEntitySource source)
	{
		if (Main.netMode != 0 || player.whoAmI != Main.myPlayer || player.isaLoadouts == null)
		{
			return;
		}
		lock (Gate)
		{
			LoadoutSet own = player.isaLoadouts.Own;
			foreach (EquipmentLoadout loadout in own.Extras)
			{
				loadout.TryDroppingItems(player, source);
			}
			own.Worn = -1;
			own.Extras.Clear();
		}
	}

	public static int ColorOf(Player player)
	{
		return (player == Main.LocalPlayer && !Main.gameMenu && IsWorn) ? ColorIndex : player.CurrentLoadoutIndex;
	}
}
