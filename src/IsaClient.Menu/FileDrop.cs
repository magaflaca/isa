using System;
using System.IO;
using System.Linq;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using IsaClient.Building;
using IsaClient.Core;

namespace IsaClient.Menu;

/// <summary>Files dropped on the game window: pictures for pixel art, .plr characters and .gba / .nds / PSP games.</summary>
public static class FileDrop
{
	private static bool _dropTargetRegistered;

	private static readonly string[] _imageExtensions = IsaClient.Building.PhotoImport.Extensions;

	/// <summary>Registers the game window as a drop target (main thread, once the window exists).</summary>
	internal static void EnsureDropTarget()
	{
		if (_dropTargetRegistered || Main.instance == null)
		{
			return;
		}
		_dropTargetRegistered = true;
		try
		{
			_watch = Watch();
			SDL3.SDL.SDL_SetEventEnabled((uint)SDL3.SDL.SDL_EventType.SDL_EVENT_DROP_FILE, true);
			SDL3.SDL.SDL_AddEventWatch(_watch, IntPtr.Zero);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}

	private static SDL3.SDL.SDL_EventFilter _watch;

	private unsafe static SDL3.SDL.SDL_EventFilter Watch()
	{
		return OnSdlEvent;
	}

	private static readonly System.Collections.Generic.List<string> _dropped = new System.Collections.Generic.List<string>();

	private unsafe static bool OnSdlEvent(IntPtr userdata, SDL3.SDL.SDL_Event* evt)
	{
		try
		{
			SDL3.SDL.SDL_EventType type = (SDL3.SDL.SDL_EventType)evt->type;
			if (type == SDL3.SDL.SDL_EventType.SDL_EVENT_DROP_BEGIN)
			{
				lock (_dropped)
				{
					_dropped.Clear();
				}
			}
			else if (type == SDL3.SDL.SDL_EventType.SDL_EVENT_DROP_FILE && evt->drop.data != null)
			{
				string path = Utf8(evt->drop.data);
				lock (_dropped)
				{
					_dropped.Add(path);
				}
			}
			else if (type == SDL3.SDL.SDL_EventType.SDL_EVENT_DROP_COMPLETE)
			{
				string[] files;
				lock (_dropped)
				{
					files = _dropped.ToArray();
					_dropped.Clear();
				}
				if (files.Length != 0)
				{
					Main.QueueMainThreadAction(delegate
					{
						Dropped(files);
					});
				}
			}
		}
		catch
		{
		}
		return true;
	}

	private unsafe static string Utf8(byte* text)
	{
		int length = 0;
		while (text[length] != 0)
		{
			length++;
		}
		return System.Text.Encoding.UTF8.GetString(text, length);
	}

	private static void Dropped(string[] files)
	{
		string file = files[0];
		string[] psp = files.Where(IsPspFile).ToArray();
		string[] roms = files.Where(f => IsGbaFile(f) && !psp.Contains(f)).ToArray();
		if (psp.Length != 0)
		{
			IsaClient.Psp.PspWindow.AddDroppedGames(psp);
			SoundEngine.PlaySound(10);
		}
		if (roms.Length != 0)
		{
			OnGamesDropped(roms);
		}
		else if (psp.Length == 0)
		{
			OnFileDropped(file);
		}
	}

	private static bool IsPspFile(string path)
	{
		if (Directory.Exists(path))
		{
			return File.Exists(Path.Combine(path, "EBOOT.PBP"));
		}
		string ext = Path.GetExtension(path).ToLowerInvariant();
		return IsaClient.Psp.PspLibrary.Accepts(path) || (ext == ".zip" && IsaClient.Psp.PspLibrary.ZipHasGame(path));
	}

	private static bool IsGbaFile(string path)
	{
		string ext = Path.GetExtension(path).ToLowerInvariant();
		return ext == ".gba" || ext == ".nds" || ext == ".zip";
	}

	/// <summary>Game Boy Advance and DS games (.gba, .nds, or a .zip with them): into the library, Games page opened.</summary>
	private static void OnGamesDropped(string[] files)
	{
		if (IsaClient.Gba.PokemonWindow.AddDroppedGames(files))
		{
			SoundEngine.PlaySound(10);
			return;
		}
		if (!Main.gameMenu)
		{
			ClientChat.Error(IsaClient.Gba.PokemonGame.Problem ?? "That isn't a Game Boy Advance or DS game.");
		}
	}

	private static void OnFileDropped(string path)
	{
		string ext = Path.GetExtension(path).ToLowerInvariant();
		if (ext == ".plr")
		{
			PlayerFileDropDialog.Open(path);
			return;
		}
		if (ext == ".wld")
		{
			PlayerFileDropDialog.OpenWorld(path);
			return;
		}
		if (ext == IsaClient.Building.TileMapFiles.Extension && !Main.gameMenu)
		{
			IsaClient.Building.TileMapFiles.Open(path);
			return;
		}
		if (IsaClient.Songs.SongFiles.Accepts(path))
		{
			IsaClient.Songs.SongFiles.Open(path);
			return;
		}
		bool isSchematic = ext == ".teditsch";
		bool isImage = _imageExtensions.Contains(ext);
		if (!isSchematic && !isImage)
		{
			if (!Main.gameMenu)
			{
				ClientChat.Error("Drop a .plr character, a .wld world, a .TEditSch schematic, a song (.isasong, MIDI or audio), a .gba / .nds / PSP game or an image (png, jpg, webp, bmp, gif...).");
			}
			return;
		}
		if (Main.gameMenu)
		{
			SoundEngine.PlaySound(12);
			return;
		}
		SoundEngine.PlaySound(10);
		ClientChat.Info("Loaded " + Path.GetFileName(path) + " from drag & drop.");
		if (isSchematic)
		{
			SchematicFiles.ForcedDialogPath = path;
			SchematicFiles.Load();
		}
		else
		{
			PixelArt.DrawPhotoMode = false;
			SchematicFiles.ForcedDialogPath = path;
			PixelArt.LoadPhotosFromFile();
		}
	}
}
