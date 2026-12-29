using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using IsaClient.Core;
using IsaClient.Music;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Graphics;
using Terraria;
using Terraria.GameContent;
using I = Terraria.ID.ItemID;

namespace IsaClient.Community;

public static class MentionAlerts
{
	public sealed class Tone
	{
		public readonly string Id;

		public readonly string Name;

		public readonly string Asset;

		public readonly int Icon;

		public Tone(string id, string name, string asset, int icon)
		{
			Id = id;
			Name = name;
			Asset = asset;
			Icon = icon;
		}
	}

	private sealed class Pcm
	{
		public short[] Samples;

		public int Channels;

		public int Rate;
	}

	private sealed class ArraySource : IPcmSource
	{
		private readonly Pcm _pcm;

		private int _at;

		public ArraySource(Pcm pcm)
		{
			_pcm = pcm;
		}

		public int Channels => _pcm.Channels;

		public int SampleRate => _pcm.Rate;

		public int Read(short[] buffer, int count)
		{
			int n = Math.Min(count, _pcm.Samples.Length - _at);
			n -= n % _pcm.Channels;
			if (n <= 0)
			{
				return 0;
			}
			Array.Copy(_pcm.Samples, _at, buffer, 0, n);
			_at += n;
			return n;
		}

		public void Dispose()
		{
		}
	}

	private sealed class Alert
	{
		public string Sender;

		public string Message;

		public DateTime Time;
	}

	public const string CustomId = "custom";

	public const int MaxCustomSeconds = 6;

	public static readonly Tone[] Tones =
	{
		new Tone("crystal", "Crystal", "Item_4", I.CrystalBall),
		new Tone("bell", "Bell", "Item_35", I.Bell),
		new Tone("coins", "Coins", "Coins", I.GoldCoin),
		new Tone("pop", "Chat Pop", "Chat", I.Sign),
		new Tone("research", "Research", "Research_3", I.Book),
		new Tone("achievement", "Achievement", "Custom/achievement_complete", I.GoldCrown),
		new Tone("unlock", "Unlock", "Unlock", I.GoldenKey),
		new Tone("harp", "Harp", "Item_26", I.MagicalHarp),
		new Tone("mana", "Mana Crystal", "Item_29", I.ManaCrystal),
		new Tone("pickup", "Pickup", "Grab", I.Acorn),
		new Tone("reforge", "Best Reforge", "Custom/best_reforge", I.TinkerersWorkshop),
		new Tone("menu", "Menu", "Menu_Open", I.FallenStar)
	};

	[Setting("MentionAlertsOn")]
	public static bool Enabled;

	[Setting("MentionMyName")]
	public static bool MyName = true;

	[Setting("MentionNames")]
	public static string Names = "";

	[Setting("MentionTone")]
	public static string ToneId = "crystal";

	[Setting("MentionVolume", Min = 0.0, Max = 1.0)]
	public static float Volume = 0.8f;

	[Setting("MentionFlash")]
	public static bool Flash = true;

	[Setting("MentionBanner")]
	public static bool Banner = true;

	[Setting("MentionChatHighlight")]
	public static bool Highlight;

	[Setting("MentionOnlyAway")]
	public static bool OnlyWhenAway;

	[Setting("MentionCustomName")]
	public static string CustomName = "";

	public static readonly Color HighlightColor = new Color(255, 214, 92);

	private static readonly Regex ChatTag = new Regex("\\[(?:c|i|g|a|n)(?:/[^:\\]]*)?:([^\\]]*)\\]", RegexOptions.Compiled);

	private static readonly Regex AnglePattern = new Regex("^(?:\\[[^\\]]*\\]\\s*)*<(?<name>[^<>]{1,40})>\\s*(?<msg>.+)$", RegexOptions.Compiled);

	private static readonly Regex SenderPattern = new Regex("^(?:\\[[^\\]]*\\]\\s*)*(?<name>[^<>:\\[\\]]{1,32}?)\\s*:\\s*(?<msg>.+)$", RegexOptions.Compiled);

	private static readonly Dictionary<string, Pcm> Cache = new Dictionary<string, Pcm>();

	private static readonly List<AudioPlayer> Playing = new List<AudioPlayer>();

	private static readonly List<Alert> Banners = new List<Alert>();

	private static DateTime _lastSound = DateTime.MinValue;

	private static string _patternKey;

	private static Regex _pattern;

	public static int Count { get; private set; }

	public static string LastFrom { get; private set; } = "";

	public static string CustomPath => Path.Combine(ClientSettings.IsaClientFolder, "Sounds", "mention.wav");

	public static Tone Current => Tones.FirstOrDefault(t => t.Id == ToneId);

	public static List<string> NameList()
	{
		List<string> list = new List<string>();
		if (MyName && Main.LocalPlayer != null && !string.IsNullOrWhiteSpace(Main.LocalPlayer.name))
		{
			list.Add(Main.LocalPlayer.name.Trim());
		}
		foreach (string part in (Names ?? "").Split(new char[3] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
		{
			string name = part.Trim();
			if (name.Length >= 2 && !list.Contains(name, StringComparer.OrdinalIgnoreCase))
			{
				list.Add(name);
			}
		}
		return list;
	}

	private static Regex Pattern(List<string> names)
	{
		string key = string.Join("\n", names);
		if (key != _patternKey)
		{
			_patternKey = key;
			_pattern = (names.Count == 0) ? null : new Regex("(?<![\\p{L}\\p{N}])@?(?:" + string.Join("|", names.OrderByDescending(n => n.Length).Select(Regex.Escape)) + ")(?![\\p{L}\\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
		}
		return _pattern;
	}

	public static bool Check(string rawText, byte author)
	{
		if (!Enabled || Main.gameMenu || Main.netMode != 1 || string.IsNullOrWhiteSpace(rawText))
		{
			return false;
		}
		try
		{
			string text = ChatTag.Replace(rawText, "$1").Trim();
			string sender;
			string message;
			if (author < byte.MaxValue)
			{
				if (author == Main.myPlayer)
				{
					return false;
				}
				sender = Main.player[author].name;
				message = text;
			}
			else
			{
				Match match = AnglePattern.Match(text);
				if (!match.Success)
				{
					match = SenderPattern.Match(text);
				}
				if (!match.Success)
				{
					return false;
				}
				sender = match.Groups["name"].Value.Trim();
				message = match.Groups["msg"].Value.Trim();
				if (sender.StartsWith("From ", StringComparison.OrdinalIgnoreCase))
				{
					sender = sender.Substring(5).Trim();
				}
				else if (sender.StartsWith("To ", StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
			}
			if (Main.LocalPlayer != null && string.Equals(sender, Main.LocalPlayer.name, StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			Regex pattern = Pattern(NameList());
			if (pattern == null || !pattern.IsMatch(message))
			{
				return false;
			}
			Fire(sender, message);
			return Highlight;
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
			return false;
		}
	}

	private static void Fire(string sender, string message)
	{
		Count++;
		LastFrom = sender;
		bool away = !Main.instance.IsActive;
		if (OnlyWhenAway && !away)
		{
			return;
		}
		if ((DateTime.Now - _lastSound).TotalSeconds >= 2.0)
		{
			_lastSound = DateTime.Now;
			PlayCurrent();
		}
		if (Flash && away)
		{
			FlashWindow();
		}
		if (Banner)
		{
			lock (Banners)
			{
				Banners.Add(new Alert { Sender = sender, Message = message, Time = DateTime.Now });
				if (Banners.Count > 3)
				{
					Banners.RemoveAt(0);
				}
			}
		}
	}

	public static void Test()
	{
		PlayCurrent();
		lock (Banners)
		{
			Banners.Add(new Alert { Sender = "IsaClient", Message = IsaClient.Languages.L10n.T("This is how a mention looks and sounds."), Time = DateTime.Now });
		}
	}

	public static void PlayCurrent()
	{
		Play(ToneId);
	}

	public static void Play(string id)
	{
		Task.Run(delegate
		{
			try
			{
				Pcm pcm = Load(id);
				if (pcm != null)
				{
					Main.QueueMainThreadAction(() => Output(pcm, Volume));
				}
			}
			catch (Exception ex)
			{
				ClientLog.LogOnce(ex);
			}
		});
	}

	private static Pcm Load(string id)
	{
		lock (Cache)
		{
			if (Cache.TryGetValue(id, out Pcm cached))
			{
				return cached;
			}
		}
		Pcm pcm = null;
		if (id == CustomId)
		{
			if (File.Exists(CustomPath))
			{
				pcm = ReadWav(File.ReadAllBytes(CustomPath));
			}
		}
		else
		{
			Tone tone = Tones.FirstOrDefault(t => t.Id == id) ?? Tones[0];
			string path = Path.Combine(GameFolder.Path, "Content", "Sounds", tone.Asset.Replace('/', Path.DirectorySeparatorChar) + ".xnb");
			if (!File.Exists(path) && Main.instance?.Content?.RootDirectory != null)
			{
				path = Path.Combine(GameFolder.Path, Main.instance.Content.RootDirectory, "Sounds", tone.Asset.Replace('/', Path.DirectorySeparatorChar) + ".xnb");
			}
			if (File.Exists(path))
			{
				pcm = ReadXnb(File.ReadAllBytes(path));
			}
		}
		if (pcm != null)
		{
			lock (Cache)
			{
				Cache[id] = pcm;
			}
		}
		return pcm;
	}

	private static void Output(Pcm pcm, float volume)
	{
		if (volume <= 0f)
		{
			return;
		}
		if (HostOS.IsWindows)
		{
			lock (Playing)
			{
				Playing.RemoveAll(p => !p.IsAlive);
				AudioPlayer player = new AudioPlayer(new ArraySource(pcm), volume);
				player.Finished += delegate
				{
					try
					{
						player.Dispose();
					}
					catch (Exception)
					{
					}
				};
				Playing.Add(player);
				player.Start();
			}
			return;
		}
		byte[] bytes = new byte[pcm.Samples.Length * 2];
		Buffer.BlockCopy(pcm.Samples, 0, bytes, 0, bytes.Length);
		SoundEffect effect = new SoundEffect(bytes, pcm.Rate, (pcm.Channels == 2) ? AudioChannels.Stereo : AudioChannels.Mono);
		effect.Play(Math.Min(1f, volume), 0f, 0f);
	}

	private static Pcm ReadXnb(byte[] b)
	{
		if (b.Length < 14 || b[0] != 'X' || b[1] != 'N' || b[2] != 'B' || (b[5] & 0x80) != 0)
		{
			return null;
		}
		int i = 10;
		int readers = Read7(b, ref i);
		for (int k = 0; k < readers; k++)
		{
			int length = Read7(b, ref i);
			i += length + 4;
		}
		Read7(b, ref i);
		Read7(b, ref i);
		int formatSize = BitConverter.ToInt32(b, i);
		i += 4;
		int tag = BitConverter.ToUInt16(b, i);
		int channels = BitConverter.ToUInt16(b, i + 2);
		int rate = BitConverter.ToInt32(b, i + 4);
		int bits = BitConverter.ToUInt16(b, i + 14);
		i += formatSize;
		int dataSize = BitConverter.ToInt32(b, i);
		i += 4;
		if (tag != 1 || bits != 16 || channels < 1 || channels > 2 || i + dataSize > b.Length)
		{
			return null;
		}
		short[] samples = new short[dataSize / 2];
		Buffer.BlockCopy(b, i, samples, 0, samples.Length * 2);
		return new Pcm { Samples = samples, Channels = channels, Rate = rate };
	}

	private static int Read7(byte[] b, ref int i)
	{
		int value = 0;
		int shift = 0;
		while (true)
		{
			byte x = b[i++];
			value |= (x & 0x7F) << shift;
			shift += 7;
			if (x < 0x80)
			{
				return value;
			}
		}
	}

	private static Pcm ReadWav(byte[] b)
	{
		if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF")
		{
			return null;
		}
		int channels = 1;
		int rate = 44100;
		int i = 12;
		while (i + 8 <= b.Length)
		{
			string id = Encoding.ASCII.GetString(b, i, 4);
			int size = BitConverter.ToInt32(b, i + 4);
			if (id == "fmt ")
			{
				channels = BitConverter.ToUInt16(b, i + 10);
				rate = BitConverter.ToInt32(b, i + 12);
			}
			else if (id == "data")
			{
				int length = Math.Min(size, b.Length - i - 8);
				short[] samples = new short[length / 2];
				Buffer.BlockCopy(b, i + 8, samples, 0, samples.Length * 2);
				return new Pcm { Samples = samples, Channels = channels, Rate = rate };
			}
			i += 8 + size + (size & 1);
		}
		return null;
	}

	public static void ChooseCustom(Action<string> done)
	{
		Desktop.OpenFile("Choose a sound for mentions", new FileFilter[2]
		{
			new FileFilter("Sounds", ".mp3", ".wav", ".ogg", ".m4a", ".aac", ".flac", ".wma", ".opus"),
			new FileFilter("All files", "*")
		}, null, delegate(string path)
		{
			if (path == null)
			{
				return;
			}
			Task.Run(delegate
			{
				string error = null;
				try
				{
					float[] mono = IsaClient.Songs.AudioDecode.Mono(path, 44100, 0.0, MaxCustomSeconds, null, null);
					if (mono == null || mono.Length < 441)
					{
						throw new InvalidDataException("no sound in that file");
					}
					short[] samples = new short[mono.Length];
					float peak = 0.0001f;
					foreach (float f in mono)
					{
						peak = Math.Max(peak, Math.Abs(f));
					}
					float gain = (peak < 0.5f) ? (0.9f / peak) : 1f;
					int fade = Math.Min(samples.Length / 4, 44100 / 20);
					for (int k = 0; k < samples.Length; k++)
					{
						float v = mono[k] * gain;
						if (k >= samples.Length - fade)
						{
							v *= (samples.Length - k) / (float)fade;
						}
						samples[k] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, v * 32767f));
					}
					Directory.CreateDirectory(Path.GetDirectoryName(CustomPath));
					File.WriteAllBytes(CustomPath, Wav(samples, 1, 44100));
					lock (Cache)
					{
						Cache.Remove(CustomId);
					}
				}
				catch (Exception ex)
				{
					error = ex.Message;
				}
				Main.QueueMainThreadAction(delegate
				{
					if (error == null)
					{
						CustomName = Path.GetFileName(path);
						ToneId = CustomId;
						ClientSettings.Save();
						PlayCurrent();
					}
					done?.Invoke(error);
				});
			});
		});
	}

	private static byte[] Wav(short[] samples, int channels, int rate)
	{
		using MemoryStream stream = new MemoryStream();
		using BinaryWriter w = new BinaryWriter(stream);
		int data = samples.Length * 2;
		w.Write(Encoding.ASCII.GetBytes("RIFF"));
		w.Write(36 + data);
		w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
		w.Write(16);
		w.Write((short)1);
		w.Write((short)channels);
		w.Write(rate);
		w.Write(rate * channels * 2);
		w.Write((short)(channels * 2));
		w.Write((short)16);
		w.Write(Encoding.ASCII.GetBytes("data"));
		w.Write(data);
		byte[] bytes = new byte[data];
		Buffer.BlockCopy(samples, 0, bytes, 0, data);
		w.Write(bytes);
		w.Flush();
		return stream.ToArray();
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct FlashInfo
	{
		public uint Size;

		public IntPtr Hwnd;

		public uint Flags;

		public uint Count;

		public uint Timeout;
	}

	[DllImport("user32.dll")]
	private static extern bool FlashWindowEx(ref FlashInfo info);

	private static void FlashWindow()
	{
		try
		{
			if (HostOS.IsWindows)
			{
				IntPtr hwnd = Desktop.WindowHandle;
				if (hwnd != IntPtr.Zero)
				{
					FlashInfo info = new FlashInfo
					{
						Size = (uint)Marshal.SizeOf(typeof(FlashInfo)),
						Hwnd = hwnd,
						Flags = 3u | 12u,
						Count = 0u,
						Timeout = 0u
					};
					FlashWindowEx(ref info);
				}
			}
			else if (Engine.IsFna)
			{
				IsaClient.Fna.FnaBridge.Flash(Main.instance.Window.Handle);
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	public static void Draw(SpriteBatch sb)
	{
		Alert[] alerts;
		lock (Banners)
		{
			Banners.RemoveAll(a => (DateTime.Now - a.Time).TotalSeconds > 6.0);
			if (Banners.Count == 0)
			{
				return;
			}
			alerts = Banners.ToArray();
		}
		DynamicSpriteFont font = FontAssets.MouseText.Value;
		float y = 86f;
		foreach (Alert alert in alerts)
		{
			double age = (DateTime.Now - alert.Time).TotalSeconds;
			float inT = (float)Math.Min(1.0, age / 0.25);
			float outT = (float)Math.Min(1.0, Math.Max(0.0, (6.0 - age) / 0.5));
			float alpha = Math.Min(inT, outT);
			string head = alert.Sender + " " + IsaClient.Languages.L10n.T("mentioned you");
			string body = alert.Message;
			float bodyScale = 0.82f;
			int width = (int)Math.Min(Main.screenWidth - 40, Math.Max(300f, Math.Max(font.MeasureString(head).X * 0.9f, font.MeasureString(body).X * bodyScale) + 86f));
			while (body.Length > 8 && font.MeasureString(body).X * bodyScale > width - 86)
			{
				body = body.Substring(0, body.Length - 5) + "...";
			}
			int slide = (int)((1f - inT) * -30f);
			Rectangle box = new Rectangle((Main.screenWidth - width) / 2, (int)y + slide, width, 58);
			Utils.DrawInvBG(sb, box, new Color(38, 46, 92) * (0.95f * alpha));
			sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle(box.X + 4, box.Y + 6, 4, box.Height - 12), HighlightColor * alpha);
			float ring = (float)(age * 3.0 % 1.0);
			Vector2 bell = new Vector2(box.X + 34, box.Center.Y);
			Main.instance.LoadItem(I.Bell);
			Texture2D icon = TextureAssets.Item[I.Bell].Value;
			float swing = (float)(Math.Sin(age * 18.0) * Math.Max(0.0, 1.0 - age) * 0.5);
			sb.Draw(icon, bell, null, Color.White * alpha, swing, new Vector2(icon.Width / 2f, 2f), 1f, SpriteEffects.None, 0f);
			if (age < 1.2)
			{
				float r = 14f + ring * 16f;
				for (int k = 0; k < 16; k++)
				{
					double a = k * Math.PI / 8.0;
					sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle((int)(bell.X + Math.Cos(a) * r), (int)(bell.Y + 6 + Math.Sin(a) * r), 2, 2), HighlightColor * (alpha * (1f - ring) * 0.8f));
				}
			}
			Utils.DrawBorderString(sb, head, new Vector2(box.X + 62, box.Y + 8), HighlightColor * alpha, 0.9f);
			Utils.DrawBorderString(sb, body, new Vector2(box.X + 62, box.Y + 32), Color.White * alpha, bodyScale);
			y += box.Height + 8;
		}
	}
}
