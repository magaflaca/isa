using System;
using System.Collections.Generic;
using System.IO;
using IsaClient.Core;
using IsaClient.Items;
using Newtonsoft.Json;
using Terraria;

namespace IsaClient.Loadouts;

public sealed class LoadoutSet
{
	public readonly List<EquipmentLoadout> Extras = new List<EquipmentLoadout>();

	public readonly HashSet<EquipmentLoadout> Returned = new HashSet<EquipmentLoadout>();

	public int Worn = -1;

	public EquipmentLoadout WornCopy;

	public bool IsEmpty => Worn < 0 && Extras.Count == 0;

	public void Prune()
	{
		for (int i = Extras.Count - 1; i >= 0; i--)
		{
			if (i == Worn || LoadoutItems.Any(Extras[i]))
			{
				continue;
			}
			Returned.Remove(Extras[i]);
			Extras.RemoveAt(i);
			if (Worn > i)
			{
				Worn--;
			}
		}
	}

	public void Write(BinaryWriter writer, EquipmentLoadout worn)
	{
		writer.Write(Worn);
		writer.Write(Extras.Count);
		for (int i = 0; i < Extras.Count; i++)
		{
			LoadoutItems.Write(writer, (i == Worn && worn != null) ? worn : Extras[i]);
			writer.Write(Returned.Contains(Extras[i]));
		}
		writer.Write(WornCopy != null);
		if (WornCopy != null)
		{
			LoadoutItems.Write(writer, WornCopy);
		}
	}

	public static LoadoutSet Read(BinaryReader reader)
	{
		LoadoutSet set = new LoadoutSet { Worn = reader.ReadInt32() };
		int count = reader.ReadInt32();
		for (int i = 0; i < count; i++)
		{
			EquipmentLoadout loadout = LoadoutItems.Read(reader);
			set.Extras.Add(loadout);
			if (reader.ReadBoolean())
			{
				set.Returned.Add(loadout);
			}
		}
		if (reader.ReadBoolean())
		{
			set.WornCopy = LoadoutItems.Read(reader);
		}
		if (set.Worn >= set.Extras.Count)
		{
			set.Worn = -1;
		}
		return set;
	}
}

public sealed class ServerLoadouts
{
	public string Address = "";

	public readonly HashSet<Guid> Worlds = new HashSet<Guid>();

	public LoadoutSet Set = new LoadoutSet();
}

public sealed class LoadoutBag
{
	private const byte Version = 1;

	public LoadoutSet Own = new LoadoutSet();

	public readonly List<ServerLoadouts> Servers = new List<ServerLoadouts>();

	public bool IsEmpty => Own.IsEmpty && Servers.TrueForAll(s => s.Set.IsEmpty);

	public byte[] ToBytes(EquipmentLoadout wornByOwn)
	{
		using MemoryStream stream = new MemoryStream();
		using BinaryWriter writer = new BinaryWriter(stream);
		writer.Write(Version);
		Own.Write(writer, wornByOwn);
		List<ServerLoadouts> used = Servers.FindAll(s => !s.Set.IsEmpty);
		writer.Write(used.Count);
		foreach (ServerLoadouts server in used)
		{
			writer.Write(server.Address);
			writer.Write(server.Worlds.Count);
			foreach (Guid world in server.Worlds)
			{
				writer.Write(world.ToByteArray());
			}
			server.Set.Write(writer, null);
		}
		writer.Flush();
		return stream.ToArray();
	}

	public static LoadoutBag FromBytes(byte[] data)
	{
		using MemoryStream stream = new MemoryStream(data);
		using BinaryReader reader = new BinaryReader(stream);
		byte version = reader.ReadByte();
		if (version != Version)
		{
			throw new InvalidDataException("Loadouts of version " + version);
		}
		LoadoutBag bag = new LoadoutBag { Own = LoadoutSet.Read(reader) };
		int servers = reader.ReadInt32();
		for (int i = 0; i < servers; i++)
		{
			ServerLoadouts server = new ServerLoadouts { Address = reader.ReadString() };
			int worlds = reader.ReadInt32();
			for (int w = 0; w < worlds; w++)
			{
				server.Worlds.Add(new Guid(reader.ReadBytes(16)));
			}
			server.Set = LoadoutSet.Read(reader);
			bag.Servers.Add(server);
		}
		return bag;
	}
}

public static class LoadoutItems
{
	private const int GameVersion = 329;

	private const byte NoMore = 255;

	public static IEnumerable<Item> All(EquipmentLoadout loadout)
	{
		foreach (Item item in loadout.Armor)
		{
			yield return item;
		}
		foreach (Item item in loadout.Dye)
		{
			yield return item;
		}
	}

	public static bool Any(EquipmentLoadout loadout)
	{
		foreach (Item item in All(loadout))
		{
			if (!item.IsAir)
			{
				return true;
			}
		}
		return false;
	}

	public static EquipmentLoadout WornBy(Player player)
	{
		return new EquipmentLoadout { Armor = (Item[])player.armor.Clone(), Dye = (Item[])player.dye.Clone(), Hide = (bool[])player.hideVisibleAccessory.Clone() };
	}

	public static EquipmentLoadout Copy(EquipmentLoadout loadout)
	{
		return new EquipmentLoadout { Armor = Array.ConvertAll(loadout.Armor, i => i.Clone()), Dye = Array.ConvertAll(loadout.Dye, i => i.Clone()), Hide = (bool[])loadout.Hide.Clone() };
	}

	public static bool Alike(Item a, Item b)
	{
		return !a.IsAir && !b.IsAir && a.type == b.type && a.prefix == b.prefix;
	}

	public static bool AllWorn(EquipmentLoadout loadout, EquipmentLoadout worn)
	{
		for (int i = 0; i < loadout.Armor.Length; i++)
		{
			if (!loadout.Armor[i].IsAir && !Alike(loadout.Armor[i], worn.Armor[i]))
			{
				return false;
			}
		}
		for (int i = 0; i < loadout.Dye.Length; i++)
		{
			if (!loadout.Dye[i].IsAir && !Alike(loadout.Dye[i], worn.Dye[i]))
			{
				return false;
			}
		}
		return Any(loadout);
	}

	public static bool MostlyWorn(EquipmentLoadout loadout, EquipmentLoadout worn)
	{
		List<Item> items = new List<Item>(All(loadout));
		List<Item> there = new List<Item>(All(worn));
		int total = 0;
		int inPlace = 0;
		for (int i = 0; i < items.Count; i++)
		{
			total += items[i].IsAir ? 0 : 1;
			inPlace += Alike(items[i], there[i]) ? 1 : 0;
		}
		return inPlace * 2 >= total;
	}

	public static EquipmentLoadout Without(EquipmentLoadout loadout, IEnumerable<Item> taken)
	{
		List<Item> left = new List<Item>(taken);
		EquipmentLoadout copy = Copy(loadout);
		foreach (Item item in All(copy))
		{
			int at = left.FindIndex(i => Alike(i, item));
			if (at >= 0)
			{
				left.RemoveAt(at);
				item.TurnToAir();
			}
		}
		return copy;
	}

	public static void Write(BinaryWriter writer, EquipmentLoadout loadout)
	{
		loadout.Serialize(writer);
		byte index = 0;
		foreach (Item item in All(loadout))
		{
			if (!item.IsAir && (item.isaMark != null || item.modifiedByItemMods))
			{
				writer.Write(index);
				writer.Write(JsonConvert.SerializeObject(ItemDesign.Capture(item)));
			}
			index++;
		}
		writer.Write(NoMore);
	}

	private static ItemDesign Design(string text)
	{
		try
		{
			return JsonConvert.DeserializeObject<ItemDesign>(text);
		}
		catch (JsonException ex)
		{
			ClientLog.LogException(ex);
			return null;
		}
	}

	public static EquipmentLoadout Read(BinaryReader reader)
	{
		EquipmentLoadout loadout = new EquipmentLoadout();
		loadout.Deserialize(reader, GameVersion);
		for (byte index = reader.ReadByte(); index != NoMore; index = reader.ReadByte())
		{
			ItemDesign design = Design(reader.ReadString());
			Item item = (index < loadout.Armor.Length) ? loadout.Armor[index] : loadout.Dye[index - loadout.Armor.Length];
			if (design == null || item.IsAir || item.type != design.Type)
			{
				continue;
			}
			int stack = item.stack;
			bool favorited = item.favorited;
			design.Apply(item);
			item.stack = stack;
			item.favorited = favorited;
		}
		foreach (Item item in All(loadout))
		{
			item.FixAgainstExploit();
		}
		return loadout;
	}
}
