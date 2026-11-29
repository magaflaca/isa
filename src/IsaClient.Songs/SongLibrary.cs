using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using IsaClient.Core;

namespace IsaClient.Songs;

public sealed class SongEntry
{
	public Song Song;

	public string Path;

	public bool BuiltIn;

	public DateTime Added;

	public int Order;

	public DateTime Edited;

	public string Id => BuiltIn ? ("builtin:" + Song.Title) : System.IO.Path.GetFileName(Path ?? "");

	public bool Favorite
	{
		get => SongLibrary.IsFavorite(this);
		set => SongLibrary.SetFavorite(this, value);
	}
}

public static class SongLibrary
{
	private static List<SongEntry> _entries;

	private static HashSet<string> _favorites;

	private static Dictionary<string, (int Score, DateTime Last)> _activity;

	private static readonly HashSet<string> _touchedThisSession = new HashSet<string>();

	public static int Version { get; private set; }

	public static string Folder => Path.Combine(ClientSettings.IsaClientFolder, "Songs");

	private static string FavoritesFile => Path.Combine(Folder, "favorites.txt");

	private static string ActivityFile => Path.Combine(Folder, "activity.txt");

	public static List<SongEntry> All
	{
		get
		{
			if (_entries == null)
			{
				Reload();
			}
			return _entries;
		}
	}

	public static void Reload()
	{
		List<SongEntry> list = new List<SongEntry>();
		try
		{
			using Stream stream = typeof(SongLibrary).Assembly.GetManifestResourceStream("IsaClient.Assets.Songs.json");
			if (stream != null)
			{
				using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
				foreach (Song s in SongFormat.Read(reader.ReadToEnd()))
				{
					list.Add(new SongEntry { Song = s, BuiltIn = true, Added = DateTime.MinValue, Order = list.Count });
				}
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
		try
		{
			Directory.CreateDirectory(Folder);
			foreach (string file in Directory.GetFiles(Folder, "*" + SongFormat.Extension))
			{
				try
				{
					Song s = SongFormat.Read(File.ReadAllText(file)).FirstOrDefault();
					if (s != null)
					{
						list.Add(new SongEntry { Song = s, Path = file, Added = File.GetCreationTime(file), Edited = File.GetLastWriteTime(file), Order = list.Count });
					}
				}
				catch (Exception ex)
				{
					ClientLog.LogOnce(ex);
				}
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
		_entries = list;
		Version++;
	}

	public static IEnumerable<SongEntry> Mine => All.Where(e => !e.BuiltIn);

	public static IEnumerable<SongEntry> Ordered => Sort(All);

	public static IEnumerable<SongEntry> Sort(IEnumerable<SongEntry> list)
	{
		return list.OrderByDescending(e => Activity(e).Last).ThenByDescending(e => Activity(e).Score).ThenBy(e => e.Order);
	}

	private static (int Score, DateTime Last) Activity(SongEntry e)
	{
		var a = ActivityTable.TryGetValue(e.Id, out var found) ? found : (0, DateTime.MinValue);
		return (a.Item1, (e.Edited > a.Item2) ? e.Edited : a.Item2);
	}

	public static int Plays(SongEntry e) => Activity(e).Score;

	public static void CountPlay(SongEntry e)
	{
		Bump(e);
	}

	public static void Touch(SongEntry e)
	{
		if (e == null)
		{
			return;
		}
		if (_touchedThisSession.Add(e.Id))
		{
			Bump(e);
			return;
		}
		var a = Activity(e);
		ActivityTable[e.Id] = (a.Score, DateTime.Now);
		SaveActivity();
		Version++;
	}

	private static void Bump(SongEntry e)
	{
		if (e == null)
		{
			return;
		}
		var a = Activity(e);
		ActivityTable[e.Id] = (a.Score + 1, DateTime.Now);
		SaveActivity();
		Version++;
	}

	private static Dictionary<string, (int Score, DateTime Last)> ActivityTable
	{
		get
		{
			if (_activity == null)
			{
				_activity = new Dictionary<string, (int, DateTime)>(StringComparer.OrdinalIgnoreCase);
				try
				{
					if (File.Exists(ActivityFile))
					{
						foreach (string line in File.ReadAllLines(ActivityFile))
						{
							string[] parts = line.Split(new[] { '|' }, 3);
							if (parts.Length == 3 && int.TryParse(parts[0], out int score) && long.TryParse(parts[1], out long ticks))
							{
								_activity[parts[2]] = (score, new DateTime(Math.Max(0L, Math.Min(DateTime.MaxValue.Ticks, ticks))));
							}
						}
					}
				}
				catch (Exception ex)
				{
					ClientLog.LogOnce(ex);
				}
			}
			return _activity;
		}
	}

	private static void SaveActivity()
	{
		try
		{
			Directory.CreateDirectory(Folder);
			File.WriteAllLines(ActivityFile, ActivityTable.Select(kv => kv.Value.Score + "|" + kv.Value.Last.Ticks + "|" + kv.Key));
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	private static void MoveActivity(string from, string to)
	{
		if (from == to || !ActivityTable.TryGetValue(from, out var a))
		{
			return;
		}
		ActivityTable.Remove(from);
		ActivityTable[to] = a;
		SaveActivity();
	}

	public static SongEntry Find(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return null;
		}
		text = text.Trim();
		return All.FirstOrDefault(e => e.Song.Title.Equals(text, StringComparison.OrdinalIgnoreCase)) ?? All.FirstOrDefault(e => e.Song.Title.StartsWith(text, StringComparison.OrdinalIgnoreCase)) ?? All.FirstOrDefault(e => e.Song.Title.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
	}

	public static SongEntry Add(Song song)
	{
		SongEntry entry = new SongEntry { Song = song, Added = DateTime.Now, Order = All.Count };
		entry.Path = FreePath(song.Title);
		Write(entry);
		All.Add(entry);
		Touch(entry);
		Version++;
		return entry;
	}

	public static void Save(SongEntry entry)
	{
		if (entry == null)
		{
			return;
		}
		if (entry.BuiltIn)
		{
			return;
		}
		Write(entry);
		Touch(entry);
		Version++;
	}

	private static void Write(SongEntry entry)
	{
		Directory.CreateDirectory(Folder);
		string tmp = entry.Path + ".tmp";
		File.WriteAllText(tmp, SongFormat.Write(entry.Song), new UTF8Encoding(false));
		if (File.Exists(entry.Path))
		{
			File.Replace(tmp, entry.Path, null);
		}
		else
		{
			File.Move(tmp, entry.Path);
		}
	}

	public static void Rename(SongEntry entry, string title)
	{
		if (entry == null || entry.BuiltIn || string.IsNullOrWhiteSpace(title))
		{
			return;
		}
		entry.Song.Title = title.Trim();
		string wasFavorite = entry.Favorite ? entry.Id : null;
		string oldId = entry.Id;
		string target = FreePath(entry.Song.Title, entry.Path);
		Write(entry);
		if (!string.Equals(target, entry.Path, StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				File.Move(entry.Path, target);
				entry.Path = target;
			}
			catch (Exception ex)
			{
				ClientLog.LogOnce(ex);
			}
		}
		MoveActivity(oldId, entry.Id);
		if (wasFavorite != null)
		{
			Favorites.Remove(wasFavorite);
			Favorites.Add(entry.Id);
			SaveFavorites();
		}
		Version++;
	}

	public static void Delete(SongEntry entry)
	{
		if (entry == null || entry.BuiltIn)
		{
			return;
		}
		try
		{
			if (File.Exists(entry.Path))
			{
				File.Delete(entry.Path);
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
		All.Remove(entry);
		Version++;
	}

	public static string SafeName(string title)
	{
		string name = string.IsNullOrWhiteSpace(title) ? "Song" : title.Trim();
		foreach (char c in System.IO.Path.GetInvalidFileNameChars())
		{
			name = name.Replace(c, '_');
		}
		if (name.Length > 60)
		{
			name = name.Substring(0, 60).Trim();
		}
		return name;
	}

	private static string FreePath(string title, string keep = null)
	{
		Directory.CreateDirectory(Folder);
		string name = SafeName(title);
		string path = System.IO.Path.Combine(Folder, name + SongFormat.Extension);
		int n = 2;
		while (File.Exists(path) && !string.Equals(path, keep, StringComparison.OrdinalIgnoreCase))
		{
			path = System.IO.Path.Combine(Folder, name + " (" + n++ + ")" + SongFormat.Extension);
		}
		return path;
	}

	public static List<Song> ReadFile(string path)
	{
		string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
		if (ext == ".mid" || ext == ".midi")
		{
			Song midi = MidiImport.Read(File.ReadAllBytes(path), System.IO.Path.GetFileNameWithoutExtension(path));
			return (midi == null) ? new List<Song>() : new List<Song> { midi };
		}
		if (new FileInfo(path).Length > 16L * 1024 * 1024)
		{
			return new List<Song>();
		}
		return SongFormat.Read(File.ReadAllText(path));
	}

	public static void Export(IEnumerable<Song> songs, string path)
	{
		List<Song> list = songs.ToList();
		File.WriteAllText(path, (list.Count == 1) ? SongFormat.Write(list[0]) : SongFormat.WritePack(list), new UTF8Encoding(false));
	}

	private static HashSet<string> Favorites
	{
		get
		{
			if (_favorites == null)
			{
				_favorites = new HashSet<string>();
				try
				{
					if (File.Exists(FavoritesFile))
					{
						foreach (string line in File.ReadAllLines(FavoritesFile))
						{
							if (!string.IsNullOrWhiteSpace(line))
							{
								_favorites.Add(line.Trim());
							}
						}
					}
				}
				catch (Exception ex)
				{
					ClientLog.LogOnce(ex);
				}
			}
			return _favorites;
		}
	}

	internal static bool IsFavorite(SongEntry e) => Favorites.Contains(e.Id);

	internal static void SetFavorite(SongEntry e, bool on)
	{
		if (on ? Favorites.Add(e.Id) : Favorites.Remove(e.Id))
		{
			SaveFavorites();
			Version++;
		}
	}

	private static void SaveFavorites()
	{
		try
		{
			Directory.CreateDirectory(Folder);
			File.WriteAllLines(FavoritesFile, Favorites);
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}
}
