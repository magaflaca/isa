using System;
using System.Collections.Generic;
using IsaClient.Core;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.Drawing;

namespace IsaClient.Songs;

public static class SongVisuals
{
	private enum Kind
	{
		None,
		Particle,
		HarpNotes,
		LocalNotes
	}

	private sealed class Effect
	{
		public string Name;

		public Kind Kind;

		public ParticleOrchestraType Particle;

		public bool Everyone => Kind == Kind.Particle || Kind == Kind.HarpNotes;
	}

	private static readonly Effect[] Effects =
	{
		new Effect { Name = "Off", Kind = Kind.None },
		new Effect { Name = "Stellar Tune sparkles", Kind = Kind.Particle, Particle = ParticleOrchestraType.StellarTune },
		new Effect { Name = "Harp notes", Kind = Kind.HarpNotes },
		new Effect { Name = "Rainbow Rod stars", Kind = Kind.Particle, Particle = ParticleOrchestraType.RainbowRodHit },
		new Effect { Name = "Keybrand flash", Kind = Kind.Particle, Particle = ParticleOrchestraType.Keybrand },
		new Effect { Name = "Princess sparkles", Kind = Kind.Particle, Particle = ParticleOrchestraType.PrincessWeapon },
		new Effect { Name = "Silver sparkles", Kind = Kind.Particle, Particle = ParticleOrchestraType.SilverBulletSparkle },
		new Effect { Name = "Excalibur light", Kind = Kind.Particle, Particle = ParticleOrchestraType.Excalibur },
		new Effect { Name = "Terra Blade glow", Kind = Kind.Particle, Particle = ParticleOrchestraType.TerraBlade },
		new Effect { Name = "Stardust burst", Kind = Kind.Particle, Particle = ParticleOrchestraType.StardustPunch },
		new Effect { Name = "Harpy feathers", Kind = Kind.Particle, Particle = ParticleOrchestraType.HarpyCharm },
		new Effect { Name = "Leaf crystals", Kind = Kind.Particle, Particle = ParticleOrchestraType.ChlorophyteLeafCrystalPassive },
		new Effect { Name = "Floating notes (only you)", Kind = Kind.LocalNotes }
	};

	[Setting("SongNoteEffect")]
	public static int EffectIndex = 1;

	[Setting("SongNoteColors")]
	public static int NoteColors;

	[Setting("SongNoteAmount", Min = 1, Max = 3)]
	public static int Amount = 2;

	[Setting("SongShowInstrument")]
	public static bool ShowInstrument = true;

	public static readonly string[] ColorModes = { "Instrument colors", "Rainbow by pitch", "White" };

	public static readonly string[] Amounts = { "", "Few", "Some", "Many" };

	public static int EffectCount => Effects.Length;

	private static Effect Current => Effects[Math.Max(0, Math.Min(Effects.Length - 1, EffectIndex))];

	public static string EffectName => Current.Name;

	public static bool EffectForEveryone => Current.Everyone;

	public static bool LocalNotes => Current.Kind == Kind.LocalNotes;

	private struct Particle
	{
		public Vector2 Position;

		public Vector2 Velocity;

		public float Life;

		public float MaxLife;

		public Color Color;

		public int Texture;

		public float Phase;

		public float Scale;
	}

	private static readonly List<Particle> _particles = new List<Particle>();

	private static readonly Random _random = new Random();

	private static bool _hooked;

	private static double _nextEffect;

	private static SongInstrument _heldInstrument;

	private static double _heldUntil;

	private static float _swing;

	public static void Ensure()
	{
		if (_hooked)
		{
			return;
		}
		_hooked = true;
		SongPlayer.NotePlayed += OnNote;
	}

	private static double Interval => Amount switch
	{
		1 => 0.3,
		3 => 0.07,
		_ => 0.14
	};

	private static void OnNote(SongTrack track, SongNote note, float velocity)
	{
		if (Main.gameMenu || Main.dedServ || Main.LocalPlayer == null || !Main.LocalPlayer.active || Main.LocalPlayer.dead)
		{
			return;
		}
		double now = Main.GlobalTimeWrappedHourly;
		_heldInstrument = track.Instrument;
		_heldUntil = now + 0.9;
		_swing = 1f;
		if (now < _nextEffect && now > _nextEffect - 5.0)
		{
			return;
		}
		_nextEffect = now + Interval;
		try
		{
			Player me = Main.LocalPlayer;
			Vector2 at = me.Top + new Vector2((float)(_random.NextDouble() * 2.0 - 1.0) * 14f, -4f - (float)_random.NextDouble() * 10f);
			switch (Current.Kind)
			{
			case Kind.Particle:
				ParticleOrchestrator.BroadcastOrRequestParticleSpawn(Current.Particle, new ParticleOrchestraSettings
				{
					PositionInWorld = at,
					MovementVector = new Vector2(0f, -1.5f)
				});
				break;
			case Kind.HarpNotes:
			{
				float angle = -MathHelper.PiOver2 + (float)(_random.NextDouble() - 0.5) * 1.4f;
				Vector2 speed = new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle)) * 3.2f;
				Projectile.NewProjectile(me.GetProjectileSource_Misc(0), at, speed, 76 + _random.Next(3), 0, 0f, Main.myPlayer);
				break;
			}
			case Kind.LocalNotes:
				Spawn(track.Instrument, note.Key, velocity, at);
				break;
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	public static Color NoteColor(SongInstrument instrument, int key)
	{
		switch (NoteColors)
		{
		case 1:
		{
			float hue = Instruments.Melodic(instrument) ? ((key - Instruments.MelodicLow) / 25f) : ((int)instrument * 0.18f + key * 0.07f);
			return Main.hslToRgb(hue % 1f, 0.85f, 0.65f);
		}
		case 2:
			return Color.White;
		default:
			return Instruments.Color(instrument);
		}
	}

	private static void Spawn(SongInstrument instrument, int key, float velocity, Vector2 at)
	{
		if (_particles.Count >= 160)
		{
			return;
		}
		Player me = Main.LocalPlayer;
		float side = (float)(_random.NextDouble() * 2.0 - 1.0);
		Particle p = new Particle
		{
			Position = at,
			Velocity = new Vector2(side * 0.6f + me.velocity.X * 0.3f, -1.4f - (float)_random.NextDouble() * 0.9f - (Instruments.Melodic(instrument) ? (key + 12) * 0.03f : 0f)),
			MaxLife = 70f + _random.Next(30),
			Color = NoteColor(instrument, key),
			Texture = _random.Next(3),
			Phase = (float)(_random.NextDouble() * Math.PI * 2.0),
			Scale = 0.75f + 0.35f * Math.Max(0.2f, velocity)
		};
		p.Life = p.MaxLife;
		_particles.Add(p);
	}

	public static void Update()
	{
		Ensure();
		_swing *= 0.82f;
		if (_particles.Count == 0)
		{
			return;
		}
		if (Main.gameMenu)
		{
			_particles.Clear();
			return;
		}
		for (int i = _particles.Count - 1; i >= 0; i--)
		{
			Particle p = _particles[i];
			p.Life -= 1f;
			if (p.Life <= 0f)
			{
				_particles.RemoveAt(i);
				continue;
			}
			p.Phase += 0.09f;
			p.Position += p.Velocity + new Vector2((float)Math.Sin(p.Phase) * 0.45f, 0f);
			p.Velocity *= 0.985f;
			p.Velocity.Y -= 0.012f;
			_particles[i] = p;
		}
	}

	public static void DrawWorld(SpriteBatch sb)
	{
		if (Main.gameMenu)
		{
			return;
		}
		try
		{
			DrawHeld(sb);
			if (_particles.Count == 0)
			{
				return;
			}
			for (int t = 0; t < 3; t++)
			{
				Main.instance.LoadProjectile(76 + t);
			}
			foreach (Particle p in _particles)
			{
				Texture2D tex = TextureAssets.Projectile[76 + p.Texture].Value;
				float age = 1f - p.Life / p.MaxLife;
				float alpha = Math.Min(1f, age * 8f) * Math.Min(1f, p.Life / 25f);
				float wobble = (float)Math.Sin(p.Phase) * 0.18f;
				Vector2 at = p.Position - Main.screenPosition;
				sb.Draw(tex, at, null, p.Color * (alpha * 0.35f), wobble, tex.Size() / 2f, p.Scale * 1.35f, SpriteEffects.None, 0f);
				sb.Draw(tex, at, null, Color.Lerp(p.Color, Color.White, 0.25f) * alpha, wobble, tex.Size() / 2f, p.Scale, SpriteEffects.None, 0f);
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	private static void DrawHeld(SpriteBatch sb)
	{
		if (!ShowInstrument || !SongPlayer.Playing || SongPlayer.Paused || Main.GlobalTimeWrappedHourly > _heldUntil)
		{
			return;
		}
		Player me = Main.LocalPlayer;
		if (me == null || !me.active || me.dead || me.invis)
		{
			return;
		}
		int type = Instruments.Item(_heldInstrument);
		Main.instance.LoadItem(type);
		Texture2D tex = TextureAssets.Item[type].Value;
		float fade = (float)Math.Min(1.0, (_heldUntil - Main.GlobalTimeWrappedHourly) / 0.3);
		int dir = me.direction;
		Vector2 hand = me.MountedCenter + new Vector2(dir * 9f, 2f + me.gfxOffY);
		float tilt = dir * (0.35f + _swing * 0.45f);
		if (_heldInstrument == SongInstrument.Guitar)
		{
			tilt = dir * (-0.6f + _swing * 0.15f);
			hand += new Vector2(dir * -2f, 4f);
		}
		Vector2 origin = new Vector2(dir == 1 ? tex.Width * 0.25f : tex.Width * 0.75f, tex.Height * 0.8f);
		Color light = Lighting.GetColor((int)(hand.X / 16f), (int)(hand.Y / 16f));
		Color color = Color.Lerp(light, Color.White, 0.35f) * fade;
		sb.Draw(tex, hand - Main.screenPosition, null, color, tilt, origin, 0.9f, dir == 1 ? SpriteEffects.None : SpriteEffects.FlipHorizontally, 0f);
	}
}
