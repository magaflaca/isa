using System;
using Microsoft.Xna.Framework.Audio;
using Terraria;
using Terraria.Audio;
using Terraria.ID;

namespace IsaClient.Songs;

public static class SongSounds
{
	public static void PlayAsOthers(SongInstrument instrument, int key)
	{
		Player me = Main.LocalPlayer;
		if (Main.dedServ || me == null || Main.gameMenu)
		{
			Play(instrument, key, 1f, 0f);
			return;
		}
		try
		{
			float value = SongPerformer.Sent(instrument, key);
			switch (instrument)
			{
			case SongInstrument.Guitar:
				me.PlayGuitarChord(value);
				break;
			case SongInstrument.Drums:
				me.PlayDrums(value);
				break;
			default:
				Main.musicPitch = value;
				SoundEngine.PlaySound(instrument == SongInstrument.Bell ? SoundID.Item35 : (instrument == SongInstrument.Axe ? SoundID.Item47 : SoundID.Item26), me.position);
				break;
			}
		}
		catch (Exception ex)
		{
			IsaClient.Core.ClientLog.LogOnce(ex);
		}
	}

	public static void Play(SongInstrument instrument, int key, float volume, float pan)
	{
		if (Main.dedServ || volume <= 0.001f)
		{
			return;
		}
		try
		{
			SoundEffectInstance sound;
			switch (instrument)
			{
			case SongInstrument.Guitar:
				sound = SoundEngine.PlaySound(Instruments.ChordSounds[Math.Max(0, Math.Min(5, key))], -1, -1, 1, volume);
				break;
			case SongInstrument.Drums:
				sound = SoundEngine.PlaySound(Instruments.DrumSound(key), -1, -1, 1, volume);
				break;
			default:
				Main.musicPitch = Instruments.Value(instrument, key);
				sound = SoundEngine.PlaySound(instrument == SongInstrument.Bell ? SoundID.Item35 : (instrument == SongInstrument.Axe ? SoundID.Item47 : SoundID.Item26), -1, -1, 0f, volume);
				break;
			}
			if (sound != null && Math.Abs(pan) > 0.01f)
			{
				sound.Pan = Math.Max(-1f, Math.Min(1f, pan));
			}
		}
		catch (Exception ex)
		{
			IsaClient.Core.ClientLog.LogOnce(ex);
		}
	}
}
