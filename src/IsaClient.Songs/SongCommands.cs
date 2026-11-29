using System.Linq;
using IsaClient.Core;
using Terraria;

namespace IsaClient.Songs;

public static class SongCommands
{
	public static void OpenPage()
	{
		if (!Main.gameMenu)
		{
			IsaClient.Menu.InputState.TildeTerminal = true;
		}
		IsaClient.Hub.HubSongs.OpenLibrary();
		IsaClient.Hub.ClientHub.OpenPage("experimental", "Songs");
	}

	internal static void SongsCommand(CommandContext command)
	{
		OpenPage();
	}

	internal static void StudioCommand(CommandContext command)
	{
		string name = command.Rest.Trim();
		SongEntry entry = (name.Length > 0) ? SongLibrary.Find(name) : SongPlayer.Entry;
		if (entry != null)
		{
			SongStudio.Open(entry);
		}
		else
		{
			SongStudio.New();
		}
	}

	internal static void SongCommand(CommandContext command)
	{
		string rest = command.Rest.Trim();
		switch (rest.ToLowerInvariant())
		{
		case "":
			OpenPage();
			return;
		case "list":
			ClientChat.Info(IsaClient.Languages.L10n.F("Songs: {0}", string.Join(", ", SongLibrary.All.Select(e => e.Song.Title))));
			ClientChat.Info("Usage: .song <name> | stop | pause | next | perform | studio");
			return;
		case "stop":
			SongPlayer.Stop();
			return;
		case "pause":
		case "resume":
			SongPlayer.TogglePause();
			return;
		case "next":
		case "skip":
			SongPlayer.Next();
			return;
		case "perform":
			SongPerformer.Enabled = !SongPerformer.Enabled;
			ClientSettings.Save();
			ClientChat.Info(SongPerformer.Enabled ? "Perform for Everyone on: players near you hear your songs." : "Perform for Everyone off: only you hear your songs.");
			return;
		case "studio":
			StudioCommand(command);
			return;
		}
		SongEntry entry = SongLibrary.Find(rest);
		if (entry == null)
		{
			ClientChat.Error(IsaClient.Languages.L10n.F("No song called \"{0}\" (.songs shows them all).", rest));
			return;
		}
		SongPlayer.Play(entry);
		ClientChat.Info(IsaClient.Languages.L10n.F("Playing {0}", entry.Song.Title) + (SongPerformer.Active ? IsaClient.Languages.L10n.T(" for everyone around you.") : "."));
	}
}
