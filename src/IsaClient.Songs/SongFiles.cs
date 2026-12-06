using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using IsaClient.Core;
using Terraria;

namespace IsaClient.Songs;

public static class SongFiles
{
	public static bool Accepts(string path)
	{
		string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
		if (ext == SongFormat.Extension || SongConvert.IsMidi(path) || SongConvert.IsAudio(path))
		{
			return true;
		}
		if (ext == ".json" || ext == ".txt")
		{
			try
			{
				return new FileInfo(path).Length < 16L * 1024 * 1024 && SongFormat.LooksLikeSongs(File.ReadAllText(path));
			}
			catch
			{
				return false;
			}
		}
		return false;
	}

	public static void Open(string path)
	{
		try
		{
			if (SongConvert.IsAudio(path))
			{
				SongFileDialog.OpenAudio(path);
				return;
			}
			List<Song> songs = SongLibrary.ReadFile(path);
			if (songs.Count == 0)
			{
				ClientChat.Error("No songs were found in " + Path.GetFileName(path) + ".");
				return;
			}
			SongFileDialog.Open(songs, Path.GetFileName(path));
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			ClientChat.Error("Could not read " + Path.GetFileName(path) + ": " + ex.Message);
		}
	}

	public static void Import()
	{
		IsaClient.Items.ItemFiles.OpenDialog("Open songs", new[]
		{
			new IsaClient.Core.FileFilter("Songs, MIDI and audio", SongFormat.Extension, ".json", ".mid", ".midi", ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".wma"),
			new IsaClient.Core.FileFilter("Songs (*" + SongFormat.Extension + ", *.json)", SongFormat.Extension, ".json"),
			new IsaClient.Core.FileFilter("MIDI (*.mid)", ".mid", ".midi"),
			new IsaClient.Core.FileFilter("Audio", ".mp3", ".wav", ".ogg", ".m4a", ".flac", ".aac", ".wma"),
			new IsaClient.Core.FileFilter("All files", "*")
		}, multiple: true, Environment.GetFolderPath(Environment.SpecialFolder.Desktop), delegate(string[] files)
		{
			return delegate
			{
				foreach (string file in files)
				{
					Open(file);
				}
			};
		});
	}

	public static void Export(IList<Song> songs, string suggested)
	{
		if (songs == null || songs.Count == 0)
		{
			return;
		}
		List<Song> copies = songs.Select(s => s.Clone()).ToList();
		List<IsaClient.Core.FileFilter> filters = new List<IsaClient.Core.FileFilter>
		{
			new IsaClient.Core.FileFilter("IsaClient song (*" + SongFormat.Extension + ")", SongFormat.Extension),
			new IsaClient.Core.FileFilter("JSON (*.json)", ".json")
		};
		if (copies.Count == 1)
		{
			filters.Add(new IsaClient.Core.FileFilter("MIDI (*.mid)", ".mid"));
		}
		IsaClient.Items.ItemFiles.SaveDialog("Export songs", filters.ToArray(), SongLibrary.SafeName(suggested) + SongFormat.Extension, Environment.GetFolderPath(Environment.SpecialFolder.Desktop), delegate(string path)
		{
			if (Path.GetExtension(path).Equals(".mid", StringComparison.OrdinalIgnoreCase))
			{
				File.WriteAllBytes(path, MidiImport.Write(copies[0]));
			}
			else
			{
				SongLibrary.Export(copies, path);
			}
			return () => ClientChat.Info(IsaClient.Languages.L10n.F("Exported to {0}", Path.GetFileName(path)));
		});
	}

	public static void CopyToClipboard(Song song)
	{
		try
		{
			IsaClient.Core.Desktop.ClipboardText = SongFormat.Write(song, indented: false);
			ClientChat.Info("Song copied: paste it in the Songs page, or send the file to a friend.");
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	public static bool Paste()
	{
		try
		{
			string[] clipboardFiles = IsaClient.Core.Desktop.ClipboardFiles();
			if (clipboardFiles.Length > 0)
			{
				bool any = false;
				foreach (string file in clipboardFiles)
				{
					if (Accepts(file))
					{
						Open(file);
						any = true;
					}
				}
				if (any)
				{
					return true;
				}
			}
			if (IsaClient.Core.Desktop.HasClipboardText)
			{
				string text = IsaClient.Core.Desktop.ClipboardText.Trim();
				if (SongConvert.IsLink(text))
				{
					SongConvert.Start(text, HubSongsOptions.Current);
					ClientChat.Info("Converting the link in your clipboard (Experimental > Songs > Convert).");
					return true;
				}
				List<Song> songs = SongFormat.Read(text);
				if (songs.Count > 0)
				{
					SongFileDialog.Open(songs, "Clipboard");
					return true;
				}
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		ClientChat.Error("The clipboard has no song, song file or link.");
		return false;
	}

	public static string ShareFile(Song song)
	{
		string folder = Path.Combine(ClientSettings.IsaClientFolder, "Shared", "Songs");
		Directory.CreateDirectory(folder);
		string path = Path.Combine(folder, SongLibrary.SafeName(song.Title) + SongFormat.Extension);
		File.WriteAllText(path, SongFormat.Write(song, indented: false), new UTF8Encoding(false));
		return path;
	}

	public static void SendInChat(Song song)
	{
		if (Main.gameMenu)
		{
			ClientChat.Error("Join a world to send songs in the chat.");
			return;
		}
		try
		{
			IsaClient.Sharing.FileShare.Attach(ShareFile(song));
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
			ClientChat.Error("Could not send the song: " + ex.Message);
		}
	}
}

public static class HubSongsOptions
{
	public static ConvertOptions Current = new ConvertOptions();
}
