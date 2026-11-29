using IsaClient.Core;
using IsaClient.MultiClient;
using Terraria;

namespace IsaClient.Networking;

/// <summary>
/// .peektalk: chat while peeking (PeekJoin). An unspawned player that chats is kicked, so the chat goes out through a
/// bot that joins for real (a MultiClient session with your look, a name of its own because yours is taken by the peek)
/// and stays while the mode is on; what you type is sent as it (MultiClientManager's chat target).
/// </summary>
public static class PeekTalk
{
	private const int MaxNameLength = 20;

	private static ClientSession _speaker;

	public static bool Active => _speaker != null;

	/// <summary>.peektalk [name]</summary>
	internal static void Command(CommandContext command)
	{
		if (_speaker != null)
		{
			Stop();
			ClientChat.Info("Talk mode off: your chat stays here again.");
			return;
		}
		if (!PeekJoin.Active)
		{
			ClientChat.Error(PeekJoin.OnlyWhilePeeking);
			return;
		}
		string name = (command.ArgumentCount > 0) ? command.Rest.Trim() : Main.LocalPlayer.name + "_";
		if (name.Length > MaxNameLength)
		{
			name = name.Substring(0, MaxNameLength);
		}
		_speaker = MultiClientManager.CreateFor(name, Main.ActivePlayerFileData?.Path, null);
		_speaker.Connect(Netplay.ServerIPText, Netplay.ListenPort, Netplay.ServerPassword);
		MultiClientManager.SetChatTarget(_speaker);
		ClientChat.Info("Talk mode on: " + name + " joins the server for real (everyone sees it) and your chat goes out as it. .peektalk again to stop.");
	}

	public static void OnConnectionStarting()
	{
		Stop();
	}

	private static void Stop()
	{
		if (_speaker == null)
		{
			return;
		}
		MultiClientManager.Remove(_speaker);
		_speaker = null;
	}
}
