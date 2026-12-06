using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Terraria;
using Terraria.GameContent.UI.States;
using IsaClient.Core;
using IsaClient.Languages;

namespace IsaClient.Community;

public static class DiscordPresence
{
	public const string ApplicationId = "1578632631434874880";

	public const string DownloadUrl = "https://client.hacks.win/";

	public const int MaxCustomLength = 100;

	[Setting("DiscordPresence")]
	public static bool Enabled = true;

	[Setting("DiscordShowServerAddress")]
	public static bool ShowServer = true;

	[Setting("DiscordShowPlayerCount")]
	public static bool ShowPlayers;

	[Setting("DiscordShowCheatCount")]
	public static bool ShowCheats;

	[Setting("DiscordDownloadButton")]
	public static bool DownloadButton = true;

	[Setting("DiscordTopLine")]
	public static string CustomTop = "";

	[Setting("DiscordBottomLine")]
	public static string CustomBottom = "";

	public static Func<IEnumerable<string>> ActiveCheats;

	private const int OpHandshake = 0;

	private const int OpFrame = 1;

	private const int OpClose = 2;

	private const int OpPing = 3;

	private const int OpPong = 4;

	private static readonly object Gate = new object();

	private static readonly long SessionStart = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static Thread _thread;

	private static string _wanted;

	private static string _sent;

	private static int _nextCheck;

	private static long _worldStart;

	private static bool _wasInWorld;

	public static bool Connected { get; private set; }

	public static string LastTop { get; private set; } = "";

	public static string LastBottom { get; private set; } = "";

	public static void Update()
	{
		if (Main.dedServ)
		{
			return;
		}
		bool inWorld = !Main.gameMenu;
		if (inWorld != _wasInWorld)
		{
			_wasInWorld = inWorld;
			_worldStart = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			_nextCheck = 0;
		}
		if (--_nextCheck > 0)
		{
			return;
		}
		_nextCheck = 120;
		string activity = null;
		if (Enabled)
		{
			try
			{
				activity = BuildActivity();
			}
			catch (Exception ex)
			{
				ClientLog.LogOnce(ex);
			}
		}
		lock (Gate)
		{
			_wanted = activity ?? "";
		}
		if (Enabled && (_thread == null || !_thread.IsAlive))
		{
			_thread = new Thread(Run)
			{
				IsBackground = true,
				Name = "IsaClient Discord"
			};
			_thread.Start();
		}
	}

	public static void Refresh()
	{
		_nextCheck = 0;
	}

	private static string BuildActivity()
	{
		string top = Line(CustomTop) ?? AutomaticTop();
		string bottom = Line(CustomBottom) ?? AutomaticBottom();
		LastTop = top ?? "";
		LastBottom = bottom ?? "";
		JObject activity = new JObject
		{
			["type"] = 0,
			["timestamps"] = new JObject { ["start"] = Main.gameMenu ? SessionStart : _worldStart },
			["assets"] = new JObject { ["large_text"] = ClientInfo.DisplayName }
		};
		if (!string.IsNullOrEmpty(top))
		{
			activity["details"] = Fit(top);
		}
		if (!string.IsNullOrEmpty(bottom))
		{
			activity["state"] = Fit(bottom);
		}
		if (DownloadButton)
		{
			activity["buttons"] = new JArray(new JObject
			{
				["label"] = Fit(L10n.T("Download IsaClient"), 32),
				["url"] = DownloadUrl
			});
		}
		return activity.ToString(Formatting.None);
	}

	private static string AutomaticTop()
	{
		if (Main.gameMenu)
		{
			if (Main.netMode == 1 || Main.menuMode == 10 || Main.menuMode == 14)
			{
				return L10n.T("Joining a server");
			}
			if (Main.MenuUI.CurrentState is UICharacterCreation)
			{
				return L10n.T("Creating a character");
			}
			if (Main.MenuUI.CurrentState is UIWorldCreation)
			{
				return L10n.T("Creating a world");
			}
			return L10n.T("In the main menu");
		}
		string top = (Main.netMode != 1) ? L10n.T("Playing single player") : (ShowServer ? L10n.F("Playing on {0}", Main.worldName) : L10n.T("Playing on a server"));
		if (ShowCheats && ActiveCheats != null)
		{
			int cheats = ActiveCheats().Count((string c) => !string.IsNullOrEmpty(c));
			if (cheats > 0)
			{
				top += " | " + ((cheats == 1) ? L10n.T("1 cheat on") : L10n.F("{0} cheats on", cheats));
			}
		}
		return top;
	}

	private static string AutomaticBottom()
	{
		if (Main.gameMenu)
		{
			return null;
		}
		if (Main.netMode != 1)
		{
			return "❀ " + L10n.F("Exploring {0}", Main.worldName) + " ❀";
		}
		List<string> parts = new List<string>();
		if (Main.netMode == 1)
		{
			if (ShowServer)
			{
				parts.Add(Netplay.ServerIPText + ":" + Netplay.ListenPort);
			}
			if (ShowPlayers)
			{
				int players = Main.player.Count((Player p) => p != null && p.active);
				parts.Add((players == 1) ? L10n.T("1 player") : L10n.F("{0} players", players));
			}
		}
		return (parts.Count > 0) ? string.Join(" | ", parts) : null;
	}

	private static string Line(string text)
	{
		text = (text ?? "").Trim();
		return (text.Length > 0) ? text : null;
	}

	private static string Fit(string text, int max = 128)
	{
		text = text.Replace('\n', ' ').Trim();
		if (text.Length > max)
		{
			text = text.Substring(0, max - 1) + "…";
		}
		while (text.Length < 2)
		{
			text += " ";
		}
		return text;
	}

	private static void Run()
	{
		while (true)
		{
			string wanted;
			lock (Gate)
			{
				wanted = _wanted;
			}
			if (!Enabled && string.IsNullOrEmpty(_sent))
			{
				Connected = false;
				return;
			}
			Stream pipe = Connect();
			if (pipe == null)
			{
				Connected = false;
				_sent = null;
				Thread.Sleep(15000);
				continue;
			}
			try
			{
				using (pipe)
				{
					Write(pipe, OpHandshake, new JObject { ["v"] = 1, ["client_id"] = ApplicationId });
					Read(pipe);
					Connected = true;
					_sent = null;
					DateTime lastSend = DateTime.MinValue;
					while (true)
					{
						lock (Gate)
						{
							wanted = _wanted;
						}
						if (wanted != _sent || (DateTime.UtcNow - lastSend).TotalSeconds > 60.0)
						{
							string nonce = Guid.NewGuid().ToString();
							JObject command = new JObject
							{
								["cmd"] = "SET_ACTIVITY",
								["args"] = new JObject
								{
									["pid"] = Process.GetCurrentProcess().Id,
									["activity"] = string.IsNullOrEmpty(wanted) ? null : JObject.Parse(wanted)
								},
								["nonce"] = nonce
							};
							Write(pipe, OpFrame, command);
							lastSend = DateTime.UtcNow;
							if (AwaitReply(pipe, nonce))
							{
								_sent = wanted;
								if (!Enabled)
								{
									Connected = false;
									return;
								}
							}
							else
							{
								Thread.Sleep(10000);
							}
						}
						Thread.Sleep(5000);
						Drain(pipe);
					}
				}
			}
			catch (Exception)
			{
				Connected = false;
				_sent = null;
				Thread.Sleep(15000);
			}
		}
	}

	private static Stream Connect()
	{
		if (!HostOS.IsWindows)
		{
			return ConnectUnix();
		}
		for (int i = 0; i < 10; i++)
		{
			NamedPipeClientStream pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.None);
			try
			{
				pipe.Connect(200);
				return pipe;
			}
			catch (Exception)
			{
				pipe.Dispose();
			}
		}
		return null;
	}

	private static void Write(Stream pipe, int op, JObject payload)
	{
		byte[] body = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
		byte[] frame = new byte[8 + body.Length];
		BitConverter.GetBytes(op).CopyTo(frame, 0);
		BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
		body.CopyTo(frame, 8);
		pipe.Write(frame, 0, frame.Length);
		pipe.Flush();
	}

	private static Stream ConnectUnix()
	{
		List<string> folders = new List<string>();
		foreach (string variable in new[] { "XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP" })
		{
			string value = Environment.GetEnvironmentVariable(variable);
			if (!string.IsNullOrEmpty(value))
			{
				folders.Add(value);
			}
		}
		folders.Add("/tmp");
		List<string> candidates = new List<string>();
		foreach (string folder in folders)
		{
			candidates.Add(folder);
			candidates.Add(Path.Combine(folder, "app", "com.discordapp.Discord"));
			candidates.Add(Path.Combine(folder, "snap.discord"));
			candidates.Add(Path.Combine(folder, ".flatpak", "dev.vencord.Vesktop", "xdg-run"));
		}
		foreach (string folder in candidates)
		{
			for (int i = 0; i < 10; i++)
			{
				string path = Path.Combine(folder, "discord-ipc-" + i);
				System.Net.Sockets.Socket socket = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
				try
				{
					socket.Connect(new UnixSocketEndPoint(path));
					return new System.Net.Sockets.NetworkStream(socket, ownsSocket: true);
				}
				catch (Exception)
				{
					socket.Dispose();
				}
			}
		}
		return null;
	}

	private sealed class UnixSocketEndPoint : System.Net.EndPoint
	{
		private readonly string _path;

		public UnixSocketEndPoint(string path)
		{
			_path = path;
		}

		public override System.Net.Sockets.AddressFamily AddressFamily => System.Net.Sockets.AddressFamily.Unix;

		public override System.Net.SocketAddress Serialize()
		{
			byte[] bytes = Encoding.UTF8.GetBytes(_path);
			System.Net.SocketAddress address = new System.Net.SocketAddress(System.Net.Sockets.AddressFamily.Unix, 2 + bytes.Length + 1);
			for (int i = 0; i < bytes.Length; i++)
			{
				address[2 + i] = bytes[i];
			}
			address[2 + bytes.Length] = 0;
			return address;
		}

		public override System.Net.EndPoint Create(System.Net.SocketAddress socketAddress)
		{
			return new UnixSocketEndPoint(_path);
		}

		public override string ToString()
		{
			return _path;
		}
	}

	private static void Drain(Stream pipe)
	{
		while (Available(pipe) > 0)
		{
			Read(pipe);
		}
	}

	private static bool AwaitReply(Stream pipe, string nonce)
	{
		for (int i = 0; i < 20; i++)
		{
			JObject reply = Read(pipe);
			if (reply != null && (string)reply["nonce"] == nonce)
			{
				return (string)reply["evt"] != "ERROR";
			}
		}
		return false;
	}

	private static JObject Read(Stream pipe)
	{
		byte[] header = ReadExactly(pipe, 8);
		int op = BitConverter.ToInt32(header, 0);
		int length = BitConverter.ToInt32(header, 4);
		if (length < 0 || length > 1 << 20)
		{
			throw new InvalidDataException("Bad Discord frame");
		}
		byte[] body = ReadExactly(pipe, length);
		if (op == OpPing)
		{
			Write(pipe, OpPong, JObject.Parse(Encoding.UTF8.GetString(body)));
		}
		else if (op == OpClose)
		{
			throw new IOException("Discord closed the connection");
		}
		else if (op == OpFrame)
		{
			try
			{
				return JObject.Parse(Encoding.UTF8.GetString(body));
			}
			catch (JsonException)
			{
			}
		}
		return null;
	}

	private static byte[] ReadExactly(Stream stream, int count)
	{
		byte[] buffer = new byte[count];
		int done = 0;
		while (done < count)
		{
			int read = stream.Read(buffer, done, count - done);
			if (read <= 0)
			{
				throw new EndOfStreamException();
			}
			done += read;
		}
		return buffer;
	}

	[System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool PeekNamedPipe(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, IntPtr buffer, int size, IntPtr read, out int available, IntPtr left);

	private static int Available(Stream stream)
	{
		if (stream is System.Net.Sockets.NetworkStream network)
		{
			return network.DataAvailable ? 1 : 0;
		}
		NamedPipeClientStream pipe = (NamedPipeClientStream)stream;
		if (!PeekNamedPipe(pipe.SafePipeHandle, IntPtr.Zero, 0, IntPtr.Zero, out int available, IntPtr.Zero))
		{
			throw new IOException("Discord pipe closed");
		}
		return available;
	}
}
