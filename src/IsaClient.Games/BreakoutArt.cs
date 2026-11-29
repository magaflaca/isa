using System;
using System.Collections.Generic;
using System.Linq;
using IsaClient.Core;
using IsaClient.Gameplay;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.Drawing;
using Terraria.ID;

namespace IsaClient.Games;

public static class BreakoutArt
{
	public const int Width = 32;

	public const int Height = 26;

	private const int BrickColumns = Width / 2;

	private const int MaxBrickRows = 10;

	private const int BrickTop = 2;

	private const int PaddleRow = Height - 2;

	private const int NormalPaddle = 6;

	private const int WidePaddle = 10;

	private const int NarrowPaddle = 4;

	private const int MaxBalls = 6;

	private const int MaxLives = 5;

	private const int MaxPrizes = 3;

	private const double PaddleSpeed = 30.0;

	private const double PrizeFallSpeed = 6.0;

	private static readonly ushort[] Gems =
	{
		TileID.RubyGemspark, TileID.AmberGemspark, TileID.TopazGemspark, TileID.EmeraldGemspark, TileID.SapphireGemspark, TileID.AmethystGemspark
	};

	private static readonly Dictionary<ushort, short> ItemOf = new Dictionary<ushort, short>
	{
		[TileID.RubyGemspark] = ItemID.RubyGemsparkBlock,
		[TileID.AmberGemspark] = ItemID.AmberGemsparkBlock,
		[TileID.TopazGemspark] = ItemID.TopazGemsparkBlock,
		[TileID.EmeraldGemspark] = ItemID.EmeraldGemsparkBlock,
		[TileID.SapphireGemspark] = ItemID.SapphireGemsparkBlock,
		[TileID.AmethystGemspark] = ItemID.AmethystGemsparkBlock,
		[TileID.DiamondGemspark] = ItemID.DiamondGemsparkBlock,
		[TileID.CrystalBlock] = ItemID.CrystalBlock,
		[TileID.SilverBrick] = ItemID.SilverBrick,
		[TileID.GoldBrick] = ItemID.GoldBrick,
		[TileID.MartianConduitPlating] = ItemID.MartianConduitPlating,
		[TileID.HellstoneBrick] = ItemID.HellstoneBrick
	};

	private static readonly Color[] GemColors =
	{
		new Color(255, 90, 110), new Color(255, 170, 70), new Color(255, 230, 90), new Color(110, 235, 130), new Color(100, 160, 255), new Color(200, 120, 255)
	};

	private enum State
	{
		Off,
		Building,
		Ready,
		Playing,
		Cleared,
		Over
	}

	private enum Power
	{
		Wide,
		Narrow,
		Multi,
		Slow,
		Life,
		Fire,
		Sticky,
		Coins,
		Bomb
	}

	private sealed class Ball
	{
		public double X;

		public double Y;

		public double VX;

		public double VY;

		public bool Stuck;

		public double StuckOffset;

		public double StuckSince;
	}

	private sealed class Prize
	{
		public Power Power;

		public int Item;

		public double X;

		public double Y;

		public int Index = -1;

		public double Born;
	}

	private sealed class PowerInfo
	{
		public Power Power;

		public int Item;

		public string Name;

		public Color Color;

		public int Weight;
	}

	private static readonly PowerInfo[] Powers =
	{
		new PowerInfo { Power = Power.Wide, Item = ItemID.Apple, Name = "Wide paddle", Color = new Color(120, 230, 120), Weight = 14 },
		new PowerInfo { Power = Power.Multi, Item = ItemID.Cherry, Name = "Multiball", Color = new Color(255, 110, 140), Weight = 12 },
		new PowerInfo { Power = Power.Slow, Item = ItemID.Banana, Name = "Slow ball", Color = new Color(255, 230, 110), Weight = 10 },
		new PowerInfo { Power = Power.Fire, Item = ItemID.Fireblossom, Name = "Fireball", Color = new Color(255, 140, 60), Weight = 8 },
		new PowerInfo { Power = Power.Sticky, Item = ItemID.Gel, Name = "Sticky paddle", Color = new Color(110, 190, 255), Weight = 8 },
		new PowerInfo { Power = Power.Bomb, Item = ItemID.Bomb, Name = "Bomb ball", Color = new Color(255, 120, 90), Weight = 7 },
		new PowerInfo { Power = Power.Coins, Item = ItemID.GoldCoin, Name = "Bonus", Color = new Color(255, 215, 90), Weight = 10 },
		new PowerInfo { Power = Power.Life, Item = ItemID.LifeFruit, Name = "Extra life", Color = new Color(255, 100, 120), Weight = 4 },
		new PowerInfo { Power = Power.Narrow, Item = ItemID.Lemon, Name = "Small paddle", Color = new Color(220, 220, 120), Weight = 7 }
	};

	private static State _state;

	private static Rectangle _field;

	private static readonly int[,] _hp = new int[BrickColumns, MaxBrickRows];

	private static readonly int[,] _color = new int[BrickColumns, MaxBrickRows];

	private static int _brickRows;

	private static readonly int[,] _placed = new int[Width + 2, Height + 2];

	private static readonly List<Ball> _balls = new List<Ball>();

	private static readonly List<Prize> _prizes = new List<Prize>();

	private static readonly WorldBlocks _blocks = new WorldBlocks();

	private static readonly Random _rng = new Random();

	private static double _paddleX;

	private static int _paddleW = NormalPaddle;

	private static int _level;

	private static int _lives;

	private static int _score;

	private static int _hits;

	private static double _wide;

	private static double _narrow;

	private static double _slow;

	private static double _fire;

	private static double _sticky;

	private static bool _bomb;

	private static double _last;

	private static double _stateAt;

	private static bool _newBest;

	private static string _banner;

	private static Color _bannerColor;

	private static double _bannerAt;

	private static KeyboardState _prevKeys;

	public static bool Active => _state != State.Off;

	private static double Now => GameArt.Now;

	private static int LeftCount => _hp.Cast<int>().Count(h => h > 0);

	private static double Speed
	{
		get
		{
			double speed = 9.0 + (_level - 1) * 0.9 + Math.Min(3.0, _hits * 0.04);
			speed = Math.Min(18.0, speed);
			return (_slow > 0.0) ? speed * 0.62 : speed;
		}
	}

	internal static void Command(CommandContext command)
	{
		string arg = command.Rest.Trim().ToLowerInvariant();
		if (Main.gameMenu)
		{
			return;
		}
		if (arg == "stop" || arg == "off" || (arg.Length == 0 && Active))
		{
			Stop(false);
			return;
		}
		if (arg == "clear" || arg == "remove")
		{
			Stop(true);
			return;
		}
		StartAt(Main.MouseWorld.ToTileCoordinates());
	}

	public static void StartNearYou()
	{
		if (Main.gameMenu)
		{
			return;
		}
		Point me = Main.LocalPlayer.Center.ToTileCoordinates();
		StartAt(new Point(me.X, me.Y - Height / 2 - 5));
	}

	private static void StartAt(Point center)
	{
		if (Active)
		{
			Stop(true);
		}
		Rectangle field = new Rectangle(center.X - Width / 2, center.Y - Height / 2, Width, Height);
		if (!WorldGen.InWorld(field.X - 1, field.Y - 1, 10) || !WorldGen.InWorld(field.Right, field.Bottom, 10))
		{
			ClientChat.Error("Too close to the edge of the world.");
			return;
		}
		_field = field;
		_blocks.Clear();
		_balls.Clear();
		_prizes.Clear();
		Array.Clear(_hp, 0, _hp.Length);
		_brickRows = 0;
		_lives = 3;
		_level = 0;
		_score = 0;
		ReadWorld();
		_state = State.Building;
		_stateAt = Now;
		Sync();
		ClientChat.Info(IsaClient.Languages.L10n.F("Breakout: building the field ({0} blocks). Left and Right move the paddle, Up launches the ball. .breakout stops, .breakout clear removes it.", _blocks.Count));
	}

	private static void ReadWorld()
	{
		for (int y = -1; y <= Height; y++)
		{
			for (int x = -1; x <= Width; x++)
			{
				Tile tile = Main.tile[_field.X + x, _field.Y + y];
				_placed[x + 1, y + 1] = (tile != null && tile.active()) ? (tile.type + 1) : 0;
			}
		}
	}

	private static void Stop(bool remove)
	{
		if (_state == State.Playing || _state == State.Ready || _state == State.Cleared)
		{
			GameOver();
		}
		ClearPrizes();
		_blocks.Clear();
		if (remove && _field.Width > 0)
		{
			for (int y = -1; y <= Height; y++)
			{
				for (int x = -1; x <= Width; x++)
				{
					int wx = _field.X + x;
					int wy = _field.Y + y;
					Tile tile = Main.tile[wx, wy];
					if (tile != null && tile.active() && ItemOf.ContainsKey(tile.type))
					{
						_blocks.Remove(wx, wy);
					}
				}
			}
			_field = Rectangle.Empty;
			ClientChat.Info(IsaClient.Languages.L10n.F("Breakout: removing it ({0} blocks).", _blocks.Count));
		}
		else
		{
			ClientChat.Info("Breakout: stopped. The blocks stay (.breakout clear removes them).");
		}
		_state = State.Off;
		_balls.Clear();
	}

	private static void NewGame()
	{
		ClearPrizes();
		_level = 1;
		_lives = 3;
		_score = 0;
		_newBest = false;
		ResetPowers();
		Generate(_level);
		ResetBall();
		_state = State.Ready;
		_stateAt = Now;
		Banner(IsaClient.Languages.L10n.F("Level {0}", _level), new Color(140, 220, 255));
		SoundEngine.PlaySound(SoundID.MenuOpen);
	}

	private static void GameOver()
	{
		_state = State.Over;
		_stateAt = Now;
		ClearPrizes();
		_balls.Clear();
		_newBest = _score > 0 && Scores.Submit(Scores.Breakout, _score);
		if (_newBest)
		{
			SoundEngine.PlaySound(SoundID.AchievementComplete);
		}
		else
		{
			SoundEngine.PlaySound(SoundID.PlayerKilled);
		}
		Banner(_newBest ? "New best!" : "Game over", _newBest ? new Color(255, 215, 90) : new Color(255, 110, 110));
		ClientChat.Info(IsaClient.Languages.L10n.F("Breakout: game over, {0} points, level {1}. An arrow key plays again.", _score.ToString("N0"), _level));
	}

	private static void ResetPowers()
	{
		_wide = _narrow = _slow = _fire = _sticky = 0.0;
		_bomb = false;
		_paddleW = NormalPaddle;
	}

	private static void ResetBall()
	{
		_balls.Clear();
		_paddleX = (Width - _paddleW) / 2.0;
		_balls.Add(new Ball { X = _paddleX + _paddleW / 2.0, Y = PaddleRow - 0.5, Stuck = true, StuckOffset = _paddleW / 2.0, StuckSince = Now });
	}

	private static void Banner(string text, Color color)
	{
		_banner = IsaClient.Languages.L10n.T(text);
		_bannerColor = color;
		_bannerAt = Now;
	}

	#region Levels

	private static void Generate(int level)
	{
		Array.Clear(_hp, 0, _hp.Length);
		_hits = 0;
		int rows = Math.Min(MaxBrickRows, 5 + level / 2 + _rng.Next(2));
		_brickRows = rows;
		bool[,] mask = new bool[BrickColumns, rows];
		int pattern = (level == 1) ? 0 : _rng.Next(8);
		int half = BrickColumns / 2;
		for (int tries = 0; tries < 20; tries++)
		{
			Array.Clear(mask, 0, mask.Length);
			for (int r = 0; r < rows; r++)
			{
				for (int c = 0; c < half; c++)
				{
					mask[c, r] = Shape(pattern, c, r, rows, half);
				}
			}
			int count = 0;
			for (int r = 0; r < rows; r++)
			{
				for (int c = 0; c < half; c++)
				{
					mask[BrickColumns - 1 - c, r] = mask[c, r];
					count += mask[c, r] ? 2 : 0;
				}
			}
			if (count >= 24)
			{
				break;
			}
			pattern = _rng.Next(8);
		}
		int paint = _rng.Next(4);
		int shift = _rng.Next(Gems.Length);
		double silver = (level < 2) ? 0.0 : Math.Min(0.3, 0.06 + 0.03 * level);
		double gold = (level < 3) ? 0.0 : Math.Min(0.1, 0.03 + 0.01 * level);
		for (int r = 0; r < rows; r++)
		{
			for (int c = 0; c < BrickColumns; c++)
			{
				if (!mask[c, r])
				{
					continue;
				}
				int mirror = Math.Min(c, BrickColumns - 1 - c);
				int color;
				switch (paint)
				{
				case 0:
					color = r;
					break;
				case 1:
					color = mirror / 2;
					break;
				case 2:
					color = r / 2 + mirror / 3;
					break;
				default:
					color = Math.Abs(r - rows / 2) + mirror / 4;
					break;
				}
				_color[c, r] = (color + shift) % Gems.Length;
				_hp[c, r] = 1;
			}
		}
		for (int r = 0; r < rows; r++)
		{
			for (int c = 0; c < half; c++)
			{
				if (!mask[c, r])
				{
					continue;
				}
				double roll = _rng.NextDouble();
				bool below = r + 1 >= rows || !mask[c, r + 1];
				bool besideGold = (c > 0 && _hp[c - 1, r] < 0) || (c < half - 1 && _hp[c + 1, r] < 0) || c == half - 1;
				if (roll < gold && below && !besideGold)
				{
					_hp[c, r] = -1;
				}
				else if (roll < gold + silver)
				{
					_hp[c, r] = 2;
				}
				_hp[BrickColumns - 1 - c, r] = _hp[c, r];
			}
		}
		if (LeftCount == 0)
		{
			for (int c = 0; c < BrickColumns; c++)
			{
				_hp[c, 0] = 1;
				_color[c, 0] = 0;
			}
		}
	}

	private static bool Shape(int pattern, int c, int r, int rows, int half)
	{
		double cx = half - 0.5 - c;
		switch (pattern)
		{
		case 0:
			return true;
		case 1:
			return _rng.NextDouble() < 0.58;
		case 2:
			return cx <= r * 0.9 + 0.6;
		case 3:
			return cx / half + Math.Abs(r - (rows - 1) / 2.0) / (rows / 2.0) <= 1.05;
		case 4:
			return (c + r) % 2 == 0;
		case 5:
			return c % 3 != 1 || r % 3 == 0;
		case 6:
		{
			int ring = Math.Min(Math.Min(c, r), rows - 1 - r);
			return ring % 2 == 0;
		}
		default:
			return Math.Abs(Math.Sin((c + _level) * 0.7) * rows * 0.45 + rows * 0.5 - r) < 2.2;
		}
	}

	#endregion

	#region The world

	private static int Desired(int x, int y)
	{
		if (y == Height)
		{
			return TileID.HellstoneBrick;
		}
		if (x < 0 || x >= Width || y < 0)
		{
			if (y < 0 && x >= 1 && x <= MaxLives * 2 && (x - 1) % 2 == 0 && (x - 1) / 2 < _lives && _state != State.Building)
			{
				return TileID.RubyGemspark;
			}
			return TileID.MartianConduitPlating;
		}
		if (_state == State.Building)
		{
			return -1;
		}
		foreach (Ball b in _balls)
		{
			if ((int)Math.Floor(b.X) == x && (int)Math.Floor(b.Y) == y)
			{
				return TileID.DiamondGemspark;
			}
		}
		if (y == PaddleRow && _state != State.Over)
		{
			int left = PaddleLeft;
			if (x >= left && x < left + _paddleW)
			{
				return TileID.CrystalBlock;
			}
		}
		int r = y - BrickTop;
		if (r >= 0 && r < _brickRows)
		{
			int hp = _hp[x / 2, r];
			if (hp < 0)
			{
				return TileID.GoldBrick;
			}
			if (hp >= 2)
			{
				return TileID.SilverBrick;
			}
			if (hp == 1)
			{
				return Gems[_color[x / 2, r]];
			}
		}
		return -1;
	}

	private static int PaddleLeft => Math.Max(0, Math.Min(Width - _paddleW, (int)Math.Round(_paddleX)));

	private static void Sync()
	{
		if (_blocks.Count > 0 || _field.Width == 0)
		{
			return;
		}
		for (int y = -1; y <= Height; y++)
		{
			for (int x = -1; x <= Width; x++)
			{
				int want = Desired(x, y) + 1;
				int have = _placed[x + 1, y + 1];
				if (want == have)
				{
					continue;
				}
				int wx = _field.X + x;
				int wy = _field.Y + y;
				if (want == 0)
				{
					_blocks.Remove(wx, wy);
				}
				else
				{
					_blocks.Place(wx, wy, want - 1, ItemOf[(ushort)(want - 1)]);
				}
				_placed[x + 1, y + 1] = want;
			}
		}
	}

	#endregion

	#region Play

	public static void Update()
	{
		if (Main.gameMenu)
		{
			if (_state != State.Off)
			{
				_state = State.Off;
				_blocks.Clear();
				_balls.Clear();
				_prizes.Clear();
				_field = Rectangle.Empty;
			}
			return;
		}
		_blocks.Send();
		if (_state == State.Off)
		{
			return;
		}
		double now = Now;
		double dt = Math.Min(0.05, Math.Max(0.0, now - _last));
		_last = now;
		bool canInput = Main.hasFocus && !Main.drawingPlayerChat && !Main.editSign && !Main.editChest;
		KeyboardState keys = canInput ? Main.keyState : new KeyboardState();
		bool left = keys.IsKeyDown(Keys.Left);
		bool right = keys.IsKeyDown(Keys.Right);
		bool up = keys.IsKeyDown(Keys.Up) && !_prevKeys.IsKeyDown(Keys.Up);
		bool anyArrow = (left && !_prevKeys.IsKeyDown(Keys.Left)) || (right && !_prevKeys.IsKeyDown(Keys.Right)) || up || (keys.IsKeyDown(Keys.Down) && !_prevKeys.IsKeyDown(Keys.Down));
		_prevKeys = keys;
		switch (_state)
		{
		case State.Building:
			if (_blocks.Count == 0)
			{
				ClientChat.Info("Breakout: ready! An arrow key starts.");
				_state = State.Over;
				_stateAt = now - 10.0;
				Banner("Ready", new Color(140, 220, 255));
			}
			break;
		case State.Over:
			if (anyArrow && now - _stateAt > 1.0)
			{
				NewGame();
			}
			break;
		case State.Cleared:
			if (!_blocks.Frozen)
			{
				MovePaddle(left, right, dt);
			}
			if (now - _stateAt > 1.8)
			{
				_level++;
				Generate(_level);
				ResetBall();
				_state = State.Ready;
				_stateAt = now;
				Banner(IsaClient.Languages.L10n.F("Level {0}", _level), new Color(140, 220, 255));
			}
			break;
		default:
			if (!_blocks.Frozen)
			{
				Play(left, right, up, dt);
			}
			break;
		}
		UpdatePrizes(dt);
		Sync();
	}

	private static void MovePaddle(bool left, bool right, double dt)
	{
		int target = (_wide > 0.0) ? WidePaddle : ((_narrow > 0.0) ? NarrowPaddle : NormalPaddle);
		if (target != _paddleW)
		{
			_paddleX += (_paddleW - target) / 2.0;
			_paddleW = target;
		}
		int dir = (right ? 1 : 0) - (left ? 1 : 0);
		_paddleX = Math.Max(0.0, Math.Min(Width - _paddleW, _paddleX + dir * PaddleSpeed * dt));
	}

	private static void Play(bool left, bool right, bool up, double dt)
	{
		_wide = Math.Max(0.0, _wide - dt);
		_narrow = Math.Max(0.0, _narrow - dt);
		_slow = Math.Max(0.0, _slow - dt);
		_fire = Math.Max(0.0, _fire - dt);
		_sticky = Math.Max(0.0, _sticky - dt);
		MovePaddle(left, right, dt);
		if (_state == State.Ready)
		{
			Ball b = _balls[0];
			b.X = _paddleX + _paddleW / 2.0;
			b.Y = PaddleRow - 0.5;
			if (up && _blocks.Count == 0)
			{
				double angle = (_rng.NextDouble() * 2.0 - 1.0) * 0.35;
				b.Stuck = false;
				b.VX = Speed * Math.Sin(angle);
				b.VY = -Speed * Math.Cos(angle);
				_state = State.Playing;
				SoundEngine.PlaySound(SoundID.Item1);
			}
			return;
		}
		foreach (Ball b in _balls.ToList())
		{
			if (b.Stuck)
			{
				b.X = _paddleX + Math.Min(_paddleW - 0.5, Math.Max(0.5, b.StuckOffset));
				b.Y = PaddleRow - 0.5;
				if (up || Now - b.StuckSince > 2.5)
				{
					b.Stuck = false;
					Launch(b);
				}
				continue;
			}
			Move(b, dt);
		}
		_balls.RemoveAll(b => b.Y >= Height);
		if (_balls.Count == 0)
		{
			LoseLife();
			return;
		}
		if (LeftCount == 0)
		{
			LevelClear();
		}
	}

	private static void Launch(Ball b)
	{
		double rel = Math.Max(-1.0, Math.Min(1.0, (b.X - (_paddleX + _paddleW / 2.0)) / (_paddleW / 2.0)));
		double angle = rel * 1.1 + (_rng.NextDouble() - 0.5) * 0.06;
		b.VX = Speed * Math.Sin(angle);
		b.VY = -Speed * Math.Cos(angle);
	}

	private static void Move(Ball b, double dt)
	{
		double speed = Speed;
		double length = Math.Sqrt(b.VX * b.VX + b.VY * b.VY);
		if (length > 0.001)
		{
			b.VX *= speed / length;
			b.VY *= speed / length;
		}
		if (Math.Abs(b.VY) < speed * 0.3)
		{
			b.VY = Math.Sign(b.VY == 0.0 ? -1.0 : b.VY) * speed * 0.3;
			b.VX = Math.Sign(b.VX) * Math.Sqrt(Math.Max(0.0, speed * speed - b.VY * b.VY));
		}
		double distance = speed * dt;
		int steps = Math.Max(1, (int)Math.Ceiling(distance / 0.25));
		double h = dt / steps;
		for (int i = 0; i < steps; i++)
		{
			double nx = b.X + b.VX * h;
			int cx = (int)Math.Floor(nx);
			int cy = (int)Math.Floor(b.Y);
			if (cx < 0 || cx >= Width)
			{
				b.VX = -b.VX;
				Tick(0.0f);
			}
			else if (HitBrick(cx, cy))
			{
				b.VX = -b.VX;
			}
			else
			{
				b.X = nx;
			}
			double ny = b.Y + b.VY * h;
			cx = (int)Math.Floor(b.X);
			cy = (int)Math.Floor(ny);
			if (cy < 0)
			{
				b.VY = -b.VY;
				Tick(0.1f);
			}
			else if (b.VY > 0.0 && b.Y < PaddleRow && cy == PaddleRow && cx >= PaddleLeft && cx < PaddleLeft + _paddleW)
			{
				b.Y = PaddleRow - 0.01;
				if (_sticky > 0.0)
				{
					b.Stuck = true;
					b.StuckOffset = b.X - _paddleX;
					b.StuckSince = Now;
					SoundEngine.PlaySound(SoundID.NPCHit1);
					return;
				}
				Launch(b);
				Main.musicPitch = (float)((b.X / Width) * 1.2 - 0.6);
				SoundEngine.PlaySound(SoundID.Item35);
			}
			else if (HitBrick(cx, cy))
			{
				b.VY = -b.VY;
			}
			else
			{
				b.Y = ny;
			}
			if (b.Y >= Height)
			{
				return;
			}
		}
	}

	private static void Tick(float pitch)
	{
		SoundEngine.PlaySound(SoundID.MenuTick, -1, -1, 1, 0.6f, pitch);
	}

	private static bool HitBrick(int cx, int cy)
	{
		int r = cy - BrickTop;
		if (cx < 0 || cx >= Width || r < 0 || r >= _brickRows)
		{
			return false;
		}
		int c = cx / 2;
		int hp = _hp[c, r];
		if (hp == 0)
		{
			return false;
		}
		_hits++;
		if (hp < 0)
		{
			SoundEngine.PlaySound(SoundID.Tink);
			return true;
		}
		if (_bomb)
		{
			_bomb = false;
			Explode(c, r);
			return _fire <= 0.0;
		}
		if (_fire > 0.0)
		{
			Destroy(c, r);
			return false;
		}
		if (hp >= 2)
		{
			_hp[c, r] = hp - 1;
			_score += 5 * _level;
			SoundEngine.PlaySound(SoundID.Tink);
			return true;
		}
		Destroy(c, r);
		return true;
	}

	private static void Destroy(int c, int r)
	{
		if (_hp[c, r] <= 0)
		{
			return;
		}
		bool silver = _hp[c, r] >= 2;
		_hp[c, r] = 0;
		int points = (10 + 2 * (_brickRows - r) + (silver ? 20 : 0)) * (4 + _level) / 5;
		_score += points;
		if (_prizes.Count < MaxPrizes && _rng.NextDouble() < 0.13)
		{
			Drop(c, r);
		}
	}

	private static void Explode(int c, int r)
	{
		for (int dr = -1; dr <= 1; dr++)
		{
			for (int dc = -1; dc <= 1; dc++)
			{
				int cc = c + dc;
				int rr = r + dr;
				if (cc >= 0 && cc < BrickColumns && rr >= 0 && rr < _brickRows && _hp[cc, rr] > 0)
				{
					Destroy(cc, rr);
				}
			}
		}
		Vector2 at = new Vector2((_field.X + c * 2 + 1) * 16f, (_field.Y + BrickTop + r) * 16f + 8f);
		SoundEngine.PlaySound(SoundID.Item14, at);
		Effect(ParticleOrchestraType.Excalibur, at);
	}

	private static void LoseLife()
	{
		ClearPrizes();
		ResetPowers();
		_lives--;
		if (_lives <= 0)
		{
			_lives = 0;
			GameOver();
			return;
		}
		SoundEngine.PlaySound(SoundID.PlayerHit);
		Banner(IsaClient.Languages.L10n.F("{0} left", (_lives == 1) ? IsaClient.Languages.L10n.T("1 ball") : IsaClient.Languages.L10n.F("{0} balls", _lives)), new Color(255, 140, 140));
		ResetBall();
		_state = State.Ready;
		_stateAt = Now;
	}

	private static void LevelClear()
	{
		int bonus = 200 * _level + 100 * _lives;
		_score += bonus;
		ClearPrizes();
		_balls.Clear();
		ResetPowers();
		_state = State.Cleared;
		_stateAt = Now;
		Banner(IsaClient.Languages.L10n.F("Level {0} clear!  +{1}", _level, bonus), new Color(255, 215, 90));
		SoundEngine.PlaySound(SoundID.Item4);
		for (int i = 0; i < 6; i++)
		{
			Vector2 at = new Vector2((_field.X + 3 + _rng.Next(Width - 6)) * 16f, (_field.Y + 2 + _rng.Next(Height / 2)) * 16f);
			Effect((i % 2 == 0) ? ParticleOrchestraType.StellarTune : ParticleOrchestraType.Keybrand, at);
		}
	}

	private static void Effect(ParticleOrchestraType type, Vector2 at)
	{
		try
		{
			ParticleOrchestrator.BroadcastOrRequestParticleSpawn(type, new ParticleOrchestraSettings { PositionInWorld = at, MovementVector = Vector2.Zero });
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	#endregion

	#region Prizes

	private static void Drop(int c, int r)
	{
		int total = Powers.Sum(p => (p.Power == Power.Life && _lives >= MaxLives) ? 0 : p.Weight);
		int roll = _rng.Next(total);
		PowerInfo pick = Powers[0];
		foreach (PowerInfo p in Powers)
		{
			int w = (p.Power == Power.Life && _lives >= MaxLives) ? 0 : p.Weight;
			if (roll < w)
			{
				pick = p;
				break;
			}
			roll -= w;
		}
		Prize prize = new Prize { Power = pick.Power, Item = pick.Item, X = c * 2 + 1.0, Y = BrickTop + r + 0.5, Born = Now };
		Vector2 at = World(prize);
		if (Main.netMode == 0)
		{
			int index = Item.NewItem(Main.LocalPlayer.GetItemSource_Misc(0), at, prize.Item, 1, 0, NewItemOwnership.None, Vector2.Zero);
			prize.Index = (index >= 0 && index < Main.maxItems) ? index : -1;
		}
		else
		{
			ItemTools.SpawnItem(prize.Item, 1, 0, at, new Vector2(0f, 1f));
		}
		_prizes.Add(prize);
	}

	private static Vector2 World(Prize p)
	{
		return new Vector2((float)((_field.X + p.X) * 16.0), (float)((_field.Y + p.Y) * 16.0));
	}

	private static void UpdatePrizes(double dt)
	{
		bool frozen = _blocks.Frozen;
		for (int i = _prizes.Count - 1; i >= 0; i--)
		{
			Prize p = _prizes[i];
			if (!frozen && (_state == State.Playing || _state == State.Ready))
			{
				p.Y += PrizeFallSpeed * dt;
			}
			if (p.Index < 0)
			{
				Claim(p);
			}
			Vector2 at = World(p);
			if (p.Index >= 0)
			{
				WorldItem item = Main.item[p.Index];
				if (!item.active || item.type != p.Item)
				{
					p.Index = -1;
				}
				else
				{
					item.position = at - new Vector2(item.width / 2f, item.height / 2f);
					item.velocity = new Vector2(0f, (float)(PrizeFallSpeed * 16.0 / 60.0));
					item.grabDelayPlayer = 255;
					item.grabDelayTime = 30;
					if (Main.netMode == 1 && item.playerIndexTheItemIsReservedFor == Main.myPlayer && Main.GameUpdateCount % 4 == 0)
					{
						NetMessage.SendData(21, -1, -1, null, p.Index);
					}
				}
			}
			int left = PaddleLeft;
			bool caught = p.Y >= PaddleRow - 0.6 && p.Y <= PaddleRow + 1.0 && p.X >= left - 0.6 && p.X <= left + _paddleW + 0.6 && _state == State.Playing;
			if (caught)
			{
				Apply(p);
				RemoveItem(p);
				_prizes.RemoveAt(i);
			}
			else if (p.Y > Height + 1.0 || (Now - p.Born > 2.0 && p.Index < 0 && Main.netMode == 0))
			{
				RemoveItem(p);
				_prizes.RemoveAt(i);
			}
		}
	}

	private static void Claim(Prize p)
	{
		if (Now - p.Born > 3.0)
		{
			return;
		}
		Vector2 at = World(p);
		for (int i = 0; i < Main.maxItems; i++)
		{
			WorldItem item = Main.item[i];
			if (item.active && item.type == p.Item && Vector2.Distance(item.Center, at) < 64f && !_prizes.Any(o => o.Index == i))
			{
				p.Index = i;
				return;
			}
		}
	}

	private static void RemoveItem(Prize p)
	{
		if (p.Index < 0)
		{
			return;
		}
		WorldItem item = Main.item[p.Index];
		if (item.active && item.type == p.Item)
		{
			if (Main.netMode == 1)
			{
				NetMessage.SendData(151, -1, -1, null, p.Index);
			}
			item.TurnToAir();
		}
		p.Index = -1;
	}

	private static void ClearPrizes()
	{
		foreach (Prize p in _prizes)
		{
			RemoveItem(p);
		}
		_prizes.Clear();
	}

	private static void Apply(Prize p)
	{
		PowerInfo info = Powers.First(i => i.Power == p.Power);
		switch (p.Power)
		{
		case Power.Wide:
			_wide = 15.0;
			_narrow = 0.0;
			break;
		case Power.Narrow:
			_narrow = 10.0;
			_wide = 0.0;
			break;
		case Power.Slow:
			_slow = 10.0;
			break;
		case Power.Fire:
			_fire = 8.0;
			break;
		case Power.Sticky:
			_sticky = 15.0;
			break;
		case Power.Bomb:
			_bomb = true;
			break;
		case Power.Life:
			_lives = Math.Min(MaxLives, _lives + 1);
			break;
		case Power.Coins:
			_score += 250 * _level;
			break;
		case Power.Multi:
			foreach (Ball b in _balls.ToList())
			{
				for (int k = -1; k <= 1 && _balls.Count < MaxBalls; k += 2)
				{
					double angle = Math.Atan2(b.VX, -b.VY) + k * 0.45;
					_balls.Add(new Ball { X = b.X, Y = b.Y, VX = Speed * Math.Sin(angle), VY = -Speed * Math.Abs(Math.Cos(angle)), Stuck = false });
				}
			}
			break;
		}
		Vector2 at = World(p);
		CombatText.NewText(new Rectangle((int)at.X - 24, (int)at.Y - 24, 48, 16), info.Color, IsaClient.Languages.L10n.T(info.Name), dramatic: p.Power != Power.Narrow);
		if (p.Power == Power.Narrow)
		{
			SoundEngine.PlaySound(SoundID.Item16);
		}
		else
		{
			SoundEngine.PlaySound(SoundID.Grab);
		}
		Effect(ParticleOrchestraType.PrincessWeapon, at);
	}

	#endregion

	#region Drawing

	public static void DrawWorld(SpriteBatch sb)
	{
		if (_state == State.Off || Main.gameMenu || _field.Width == 0)
		{
			return;
		}
		try
		{
			Vector2 origin = new Vector2((_field.X - 1) * 16f, (_field.Y - 1) * 16f) - Main.screenPosition;
			float boxW = (Width + 2) * 16f;
			float boxH = (Height + 2) * 16f;
			if (origin.X > Main.screenWidth + 200 || origin.Y > Main.screenHeight + 200 || origin.X + boxW < -200 || origin.Y + boxH < -200)
			{
				return;
			}
			foreach (Ball b in _balls)
			{
				Vector2 c = new Vector2((float)((_field.X + b.X) * 16.0), (float)((_field.Y + b.Y) * 16.0)) - Main.screenPosition;
				Color glow = (_fire > 0.0) ? new Color(255, 140, 60) : new Color(200, 230, 255);
				GameArt.Disc(sb, c, 54f, 54f, glow * 0.22f);
				GameArt.Disc(sb, c, 26f, 26f, glow * 0.35f);
			}
			foreach (Prize p in _prizes)
			{
				if (p.Index >= 0 && Main.item[p.Index].active)
				{
					continue;
				}
				Main.instance.LoadItem(p.Item);
				Texture2D tex = Terraria.GameContent.TextureAssets.Item[p.Item].Value;
				Rectangle frame = (Main.itemAnimations[p.Item] != null) ? Main.itemAnimations[p.Item].GetFrame(tex) : tex.Bounds;
				Vector2 c = World(p) - Main.screenPosition;
				GameArt.Disc(sb, c, 36f, 36f, Color.White * 0.15f);
				sb.Draw(tex, c, frame, Color.White, 0f, frame.Size() / 2f, 1f, SpriteEffects.None, 0f);
			}
			string level = (_level > 0) ? IsaClient.Languages.L10n.F("Level {0}", _level) : "Breakout";
			Utils.DrawBorderString(sb, level, origin + new Vector2(4f, -26f), new Color(140, 220, 255), 0.9f);
			string score = _score.ToString("N0");
			Vector2 size = Terraria.GameContent.FontAssets.MouseText.Value.MeasureString(score) * 1.0f;
			Utils.DrawBorderString(sb, score, origin + new Vector2(boxW - 4f - size.X, -28f), Color.White, 1f);
			int best = Math.Max(Scores.Best(Scores.Breakout), _score);
			if (best > 0)
			{
				string text = IsaClient.Languages.L10n.F("Best {0}", best.ToString("N0"));
				Vector2 s2 = Terraria.GameContent.FontAssets.MouseText.Value.MeasureString(text) * 0.7f;
				Utils.DrawBorderString(sb, text, origin + new Vector2(boxW - 4f - s2.X, -44f), new Color(255, 215, 90), 0.7f);
			}
			List<string> powers = new List<string>();
			if (_wide > 0.0)
			{
				powers.Add(IsaClient.Languages.L10n.T("Wide") + " " + Math.Ceiling(_wide));
			}
			if (_narrow > 0.0)
			{
				powers.Add(IsaClient.Languages.L10n.T("Small") + " " + Math.Ceiling(_narrow));
			}
			if (_slow > 0.0)
			{
				powers.Add(IsaClient.Languages.L10n.T("Slow") + " " + Math.Ceiling(_slow));
			}
			if (_fire > 0.0)
			{
				powers.Add(IsaClient.Languages.L10n.T("Fire") + " " + Math.Ceiling(_fire));
			}
			if (_sticky > 0.0)
			{
				powers.Add(IsaClient.Languages.L10n.T("Sticky") + " " + Math.Ceiling(_sticky));
			}
			if (_bomb)
			{
				powers.Add(IsaClient.Languages.L10n.T("Bomb"));
			}
			if (powers.Count > 0)
			{
				Utils.DrawBorderString(sb, string.Join("   ", powers), origin + new Vector2(4f, boxH + 6f), new Color(255, 230, 150), 0.75f);
			}
			string message = null;
			Color color = Color.White;
			double age = Now - _bannerAt;
			if (_banner != null && age < 2.2)
			{
				message = _banner;
				color = _bannerColor * (float)Math.Min(1.0, (2.2 - age) * 2.0);
			}
			else if (_state == State.Ready)
			{
				message = (_blocks.Count > 0) ? IsaClient.Languages.L10n.T("Building...") : IsaClient.Languages.L10n.T("Up launches the ball");
				color = Color.White * (0.6f + 0.4f * GameArt.Pulse(1.4));
			}
			else if (_state == State.Over && Now - _stateAt > 1.0)
			{
				message = IsaClient.Languages.L10n.T("An arrow key plays");
				color = Color.White * (0.6f + 0.4f * GameArt.Pulse(1.4));
			}
			if (message != null)
			{
				float scale = (_banner != null && age < 2.2) ? (1.1f + 0.25f * GameArt.EaseBack(GameArt.Clamp01(age * 3.0))) : 1f;
				Vector2 ms = Terraria.GameContent.FontAssets.MouseText.Value.MeasureString(message) * scale;
				Vector2 at = origin + new Vector2(boxW / 2f - ms.X / 2f, boxH * 0.62f);
				Utils.DrawBorderString(sb, message, at, color, scale);
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	#endregion
}
