using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using IsaClient.Core;
using Terraria;
using Terraria.IO;

namespace IsaClient.Loadouts;

public static class LoadoutFile
{
	private static readonly byte[] Magic = Encoding.ASCII.GetBytes("IsaClientLoadout");

	private static byte[] _trailer;

	private static string BackupPath(PlayerFileData file)
	{
		using SHA1 sha = SHA1.Create();
		byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes((file.IsCloudSave ? "cloud:" : "") + file.Path.ToLowerInvariant()));
		return Path.Combine(ClientSettings.IsaClientFolder, "Loadouts", BitConverter.ToString(hash, 0, 8).Replace("-", "") + ".bin");
	}

	public static Player AsSaved(Player player, PlayerFileData file)
	{
		_trailer = null;
		LoadoutBag bag = player.isaLoadouts;
		if (bag == null)
		{
			return player;
		}
		Player saved = player;
		EquipmentLoadout worn = null;
		lock (InfiniteLoadouts.Gate)
		{
			if (InfiniteLoadouts.OnServerCharacter && file.Player == Main.LocalPlayer)
			{
				bag.Own = InfiniteLoadouts.CopyOfServerSet();
			}
			if (bag.Own.Worn >= 0)
			{
				worn = LoadoutItems.WornBy(player);
				EquipmentLoadout normal = player.Loadouts[player.CurrentLoadoutIndex];
				saved = player.IsaShallowCopy();
				saved.armor = (Item[])normal.Armor.Clone();
				saved.dye = (Item[])normal.Dye.Clone();
				saved.hideVisibleAccessory = (bool[])normal.Hide.Clone();
				saved.Loadouts = (EquipmentLoadout[])player.Loadouts.Clone();
				saved.Loadouts[player.CurrentLoadoutIndex] = new EquipmentLoadout();
			}
			if (!bag.IsEmpty)
			{
				_trailer = Trailer(bag, worn);
			}
		}
		Backup(file, _trailer);
		return saved;
	}

	public static void WriteTrailer(BinaryWriter writer)
	{
		if (_trailer != null)
		{
			writer.Write(_trailer);
		}
		_trailer = null;
	}

	private static byte[] Trailer(LoadoutBag bag, EquipmentLoadout wornByOwn)
	{
		byte[] data = bag.ToBytes(wornByOwn);
		return Magic.Concat(BitConverter.GetBytes(data.Length)).Concat(data).ToArray();
	}

	private static byte[] Payload(Func<int, byte[]> read)
	{
		byte[] magic = read(Magic.Length);
		if (magic.Length != Magic.Length || !magic.SequenceEqual(Magic))
		{
			return null;
		}
		int length = BitConverter.ToInt32(read(4), 0);
		byte[] data = read(length);
		return (data.Length == length) ? data : null;
	}

	private static LoadoutBag Parse(byte[] data)
	{
		if (data == null)
		{
			return null;
		}
		try
		{
			return LoadoutBag.FromBytes(data);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			string folder = Path.Combine(ClientSettings.IsaClientFolder, "Loadouts", "Unreadable");
			Directory.CreateDirectory(folder);
			using SHA1 sha = SHA1.Create();
			File.WriteAllBytes(Path.Combine(folder, BitConverter.ToString(sha.ComputeHash(data), 0, 8).Replace("-", "") + ".bin"), data);
			return null;
		}
	}

	public static void Read(BinaryReader reader, Player player, PlayerFileData file)
	{
		LoadoutBag bag = null;
		bool fromBackup = false;
		try
		{
			bag = Parse(Payload(reader.ReadBytes));
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		if (bag == null)
		{
			bag = ReadBackup(file);
			fromBackup = bag != null;
		}
		bag ??= new LoadoutBag();
		if (fromBackup)
		{
			bag.Own.Worn = -1;
		}
		player.isaLoadouts = bag;
	}

	public static void WearAgain(Player player)
	{
		LoadoutBag bag = player.isaLoadouts;
		if (bag == null)
		{
			return;
		}
		if (bag.Own.Worn >= 0)
		{
			player.Loadouts[player.CurrentLoadoutIndex].Swap(player);
			bag.Own.Extras[bag.Own.Worn].Swap(player);
		}
		else
		{
			InfiniteLoadouts.Adopt(bag.Own, player);
		}
	}

	private static void Backup(PlayerFileData file, byte[] trailer)
	{
		try
		{
			string path = BackupPath(file);
			if (trailer == null)
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				return;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, BitConverter.GetBytes(file.GetPlayTime().Ticks).Concat(trailer).ToArray());
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static LoadoutBag ReadBackup(PlayerFileData file)
	{
		try
		{
			string path = BackupPath(file);
			if (!File.Exists(path))
			{
				return null;
			}
			using BinaryReader reader = new BinaryReader(File.OpenRead(path));
			if (reader.ReadInt64() > file.GetPlayTime().Ticks)
			{
				return null;
			}
			return Parse(Payload(reader.ReadBytes));
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			return null;
		}
	}

	public static void SaveServerLoadouts(PlayerFileData file, LoadoutBag bag)
	{
		if (file == null || string.IsNullOrEmpty(file.Path))
		{
			return;
		}
		byte[] trailer = bag.IsEmpty ? null : Trailer(bag, null);
		Player.IsaRewriteFile(file, delegate(byte[] data)
		{
			int at = LastIndexOf(data, Magic);
			byte[] game = (at >= 0) ? data.Take(at).ToArray() : data;
			return (trailer == null) ? game : game.Concat(trailer).ToArray();
		});
		Backup(file, trailer);
	}

	private static int LastIndexOf(byte[] data, byte[] what)
	{
		for (int i = data.Length - what.Length; i >= 0; i--)
		{
			int j = 0;
			while (j < what.Length && data[i + j] == what[j])
			{
				j++;
			}
			if (j == what.Length)
			{
				return i;
			}
		}
		return -1;
	}
}
