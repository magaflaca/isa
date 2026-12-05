using System;
using Terraria;
using Terraria.Audio;
using IsaClient.Core;

namespace IsaClient.Networking;

public enum PlatformLook
{
	Monitor,
	Phone,
	Gamepad
}

public sealed class PlatformChoice
{
	public PlatformUser.Platform Id;

	public string Name;

	public string Detail;

	public bool Mobile;

	public PlatformLook Look;

	public uint Body;

	public uint Accent;
}

public static class PlatformMode
{
	public const byte PlatformPacket = 164;

	public static readonly PlatformChoice[] Choices =
	{
		new PlatformChoice { Id = PlatformUser.Platform.Unknown_PC, Name = "PC", Detail = "Terraria on Windows, Mac or Linux: what the game sends by default.", Look = PlatformLook.Monitor, Body = 0x6E7891, Accent = 0x5FB7F0 },
		new PlatformChoice { Id = PlatformUser.Platform.Steam, Name = "PC (Steam)", Detail = "A PC marked as a Steam player.", Look = PlatformLook.Monitor, Body = 0x3B4A63, Accent = 0x2A6FB3 },
		new PlatformChoice { Id = PlatformUser.Platform.Unknown_Mobile, Name = "Mobile", Detail = "Any phone or tablet: what every mobile version sends.", Mobile = true, Look = PlatformLook.Phone, Body = 0x4A4F5E, Accent = 0x7FD4F5 },
		new PlatformChoice { Id = PlatformUser.Platform.Google, Name = "Android", Detail = "Terraria from Google Play.", Mobile = true, Look = PlatformLook.Phone, Body = 0x3E4A3F, Accent = 0x8CD65A },
		new PlatformChoice { Id = PlatformUser.Platform.GameCenter, Name = "iPhone / iPad", Detail = "Terraria from the App Store.", Mobile = true, Look = PlatformLook.Phone, Body = 0xD9DCE3, Accent = 0x5C6F8F },
		new PlatformChoice { Id = PlatformUser.Platform.XBOX, Name = "Xbox", Detail = "Terraria on Xbox.", Look = PlatformLook.Gamepad, Body = 0xE6E8EC, Accent = 0x5DBB4A },
		new PlatformChoice { Id = PlatformUser.Platform.PSN, Name = "PlayStation", Detail = "Terraria on PlayStation.", Look = PlatformLook.Gamepad, Body = 0x2F3442, Accent = 0x4C8DF0 },
		new PlatformChoice { Id = PlatformUser.Platform.Nintendo, Name = "Nintendo Switch", Detail = "Terraria on Switch. Your character's name goes as the console's user name.", Look = PlatformLook.Gamepad, Body = 0xE0473F, Accent = 0x3FA7E0 },
		new PlatformChoice { Id = PlatformUser.Platform.Unknown_Console, Name = "Console", Detail = "Any console.", Look = PlatformLook.Gamepad, Body = 0x8A8F9C, Accent = 0xF0C24C },
		new PlatformChoice { Id = PlatformUser.Platform.Stadia, Name = "Stadia", Detail = "Google's cloud console, closed in 2023.", Look = PlatformLook.Gamepad, Body = 0xF2F2F2, Accent = 0xE0553C }
	};

	[Setting("Platform")]
	public static PlatformUser.Platform Chosen = PlatformUser.Platform.Unknown_PC;

	[Setting("SimulateMobile")]
	public static bool LegacyMobile;

	public static bool CanChange => Main.netMode == 0;

	public static PlatformUser.Platform Current => (LegacyMobile && Chosen == PlatformUser.Platform.Unknown_PC) ? PlatformUser.Platform.Google : Chosen;

	public static PlatformChoice CurrentChoice => Find(Current);

	public static bool IsPc => Current == PlatformUser.Platform.Unknown_PC;

	public static PlatformChoice Find(PlatformUser.Platform id)
	{
		foreach (PlatformChoice choice in Choices)
		{
			if (choice.Id == id)
			{
				return choice;
			}
		}
		return Choices[0];
	}

	public static void Choose(PlatformUser.Platform id)
	{
		if (!CanChange)
		{
			return;
		}
		Chosen = Find(id).Id;
		LegacyMobile = false;
		SoundEngine.PlaySound(12);
		ClientSettings.Save();
	}

	public static string Tooltip(PlatformChoice choice)
	{
		string text = choice.Detail;
		if (!NetworkVersion.IsLatest)
		{
			text += choice.Mobile ? "\nOn this network version only the servers that tell phones apart see it." : (choice.Id == PlatformUser.Platform.Unknown_PC ? "" : "\nOlder servers don't know platforms: there you play as a PC.");
		}
		return text;
	}

	public static void Prepare(Player player)
	{
		PlatformChoice choice = CurrentChoice;
		player.UserData.PlatformId = choice.Id;
		player.UserData.PlatformName = (choice.Id == PlatformUser.Platform.Nintendo) ? (player.name ?? string.Empty) : string.Empty;
	}

	public static void AfterSlot(int slot)
	{
		if (!CurrentChoice.Mobile || NetworkVersion.IsLatest)
		{
			return;
		}
		try
		{
			byte[] packet = new byte[7];
			BitConverter.GetBytes((ushort)packet.Length).CopyTo(packet, 0);
			packet[2] = PlatformPacket;
			packet[3] = (byte)slot;
			if (Netplay.Connection.Socket != null && Netplay.Connection.Socket.IsConnected())
			{
				Netplay.Connection.Socket.AsyncSend(packet, 0, packet.Length, Netplay.Connection.ClientWriteCallBack);
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
	}
}
