using System;
using System.Collections.Generic;
using IsaClient.Core;
using IsaClient.Movement;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameContent.Drawing;
using Terraria.ID;

namespace IsaClient.Games;

internal sealed class PingPong : IGameBoard, IGameHud, IRealtimeBoard
{
	[Setting("PongPoints")]
	public static int Points = 7;

	[Setting("PongBot")]
	public static int Bot = 1;

	public static readonly GameOption PointsOption = new GameOption
	{
		Name = "Points",
		Hint = "Points to win a game.",
		Labels = new[] { "5 points", "7 points", "11 points" },
		Values = new[] { 5, 7, 11 },
		Get = () => Points,
		Set = v => Points = v
	};

	public static readonly GameOption BotOption = new GameOption
	{
		Name = "Computer",
		Hint = "How well the computer plays.",
		Labels = new[] { "Easy", "Normal", "Hard" },
		Values = new[] { 0, 1, 2 },
		Get = () => Bot,
		Set = v => Bot = v
	};

	public static readonly PipeGame Game = new PipeGame
	{
		Id = 4,
		Name = "Ping Pong",
		Description = "Retro Pong against a player, built with real blocks in the world, so everyone around sees it. You both stand beside the table; Up and Down move your paddle.",
		Icon = ItemID.DiamondGemsparkBlock,
		Create = () => new PingPong(),
		ScoreBoard = Scores.Pong,
		TurnTime = PointsOption,
		BotLevel = BotOption,
		RealTime = true,
		Windowless = true,
		Command = ".pingpong"
	};

	public const int Width = 48;

	public const int Height = 22;

	private const int PaddleSize = 5;

	private const int HostColumn = 1;

	private const int GuestColumn = Width - 2;

	private const int Ledge = 7;

	private const double PaddleSpeed = 22.0;

	private const byte FieldMessage = 1;

	private const byte ScoreMessage = 2;

	private const byte EndMessage = 3;

	private const int Skip = -2;

	private const ushort BallTile = TileID.DiamondGemspark;

	private const ushort HostTile = TileID.SapphireGemspark;

	private const ushort GuestTile = TileID.RubyGemspark;

	private const ushort NetTile = TileID.SilverBrick;

	private const ushort WallTile = TileID.MartianConduitPlating;

	private const ushort GoalTile = TileID.HellstoneBrick;

	private static readonly Dictionary<ushort, short> ItemOf = new Dictionary<ushort, short>
	{
		[BallTile] = ItemID.DiamondGemsparkBlock,
		[HostTile] = ItemID.SapphireGemsparkBlock,
		[GuestTile] = ItemID.RubyGemsparkBlock,
		[NetTile] = ItemID.SilverBrick,
		[WallTile] = ItemID.MartianConduitPlating,
		[GoalTile] = ItemID.HellstoneBrick
	};

	private static readonly Color HostColor = new Color(110, 165, 255);

	private static readonly Color GuestColor = new Color(255, 100, 120);

	private static readonly WorldBlocks _blocks = new WorldBlocks();

	private static readonly Random _rng = new Random();

	private static Rectangle _field;

	private static bool _host;

	private static bool _building;

	private static bool _synced;

	private static bool _sendField;

	private static double _teleportAt = -1.0;

	private static double _hostPaddle;

	private static double _guestPaddle;

	private static double _ballX;

	private static double _ballY;

	private static double _ballVX;

	private static double _ballVY;

	private static double _serveAt;

	private static int _serveTo;

	private static int _hits;

	private static int _score0;

	private static int _score1;

	private static double _last;

	private static double _startedAt;

	private static string _banner;

	private static Color _bannerColor;

	private static double _bannerAt = -10.0;

	private static int _result = -1;

	private static bool _toldResult;

	public int Turn => 0;

	public int Result => _result;

	private static GameMatch Match => (GameLobby.Match != null && GameLobby.Match.Board is PingPong) ? GameLobby.Match : null;

	private static bool Live => Match != null && Match.State == MatchState.Playing;

	private static bool VsBot => Match != null && Match.VsBot;

	private static int Target
	{
		get
		{
			int target = Match?.TurnSeconds ?? 0;
			return (target >= 3 && target <= 21) ? target : Points;
		}
	}

	private static double Speed => Math.Min(30.0, 14.0 + _hits * 0.7);

	public void Reset(int firstSeat)
	{
		GameMatch match = GameLobby.Match;
		_host = match == null || match.MySeat == 0;
		_score0 = 0;
		_score1 = 0;
		_hits = 0;
		_result = -1;
		_toldResult = false;
		_hostPaddle = _guestPaddle = (Height - PaddleSize) / 2.0;
		_serveTo = (firstSeat == 0) ? 1 : 0;
		_startedAt = GameArt.Now;
		Center();
		Banner(IsaClient.Languages.L10n.F("First to {0}", Target), Color.White);
		if (_host)
		{
			if (match != null && match.Round > 0 && _field.Width > 0)
			{
				_building = false;
				_synced = true;
				_teleportAt = GameArt.Now;
			}
			else if (!ChooseField(match))
			{
				return;
			}
			_sendField = true;
		}
		else
		{
			_blocks.Clear();
			if (_field.Width > 0 && match != null && match.Round > 0)
			{
				_teleportAt = GameArt.Now;
			}
		}
	}

	private static void Center()
	{
		_ballX = Width / 2.0;
		_ballY = Height / 2.0;
		_ballVX = 0.0;
		_ballVY = 0.0;
		_serveAt = GameArt.Now + 1.8;
	}

	private static void Banner(string text, Color color)
	{
		_banner = text;
		_bannerColor = color;
		_bannerAt = GameArt.Now;
	}

	private static bool ChooseField(GameMatch match)
	{
		Point me = Main.LocalPlayer.Bottom.ToTileCoordinates();
		Point center = me;
		int ground = me.Y;
		if (match != null && !match.VsBot && match.Opponent >= 0 && match.Opponent < Main.maxPlayers && Main.player[match.Opponent].active)
		{
			Point them = Main.player[match.Opponent].Bottom.ToTileCoordinates();
			center = new Point((me.X + them.X) / 2, (me.Y + them.Y) / 2);
			ground = Math.Min(me.Y, them.Y);
		}
		Rectangle field = new Rectangle(center.X - Width / 2, ground - Height - 1, Width, Height);
		if (!WorldGen.InWorld(field.X - Ledge - 1, field.Y - 2, 10) || !WorldGen.InWorld(field.Right + Ledge + 1, field.Bottom + 1, 10))
		{
			ClientChat.Error("Ping Pong: too close to the edge of the world for the table.");
			return false;
		}
		if (field != _field)
		{
			_blocks.Clear();
			_field = field;
		}
		_building = true;
		_synced = false;
		_teleportAt = -1.0;
		return true;
	}

	public bool Apply(int seat, byte[] move)
	{
		if (move == null || move.Length == 0)
		{
			return false;
		}
		switch (move[0])
		{
		case FieldMessage:
			if (move.Length >= 9 && !_host)
			{
				Rectangle field = new Rectangle(BitConverter.ToInt32(move, 1), BitConverter.ToInt32(move, 5), Width, Height);
				if (WorldGen.InWorld(field.X - Ledge - 1, field.Y - 2, 10) && WorldGen.InWorld(field.Right + Ledge + 1, field.Bottom + 1, 10))
				{
					bool moved = field != _field;
					_field = field;
					if (moved || _teleportAt < 0.0)
					{
						_teleportAt = GameArt.Now + 1.2;
					}
				}
			}
			return true;
		case ScoreMessage:
			if (move.Length >= 3 && !_host)
			{
				if (move[1] > _score0)
				{
					Banner(IsaClient.Languages.L10n.F("Point for {0}", Name(0)), HostColor);
					SoundEngine.PlaySound(SoundID.Item4);
				}
				else if (move[2] > _score1)
				{
					Banner(IsaClient.Languages.L10n.F("Point for {0}", Name(1)), GuestColor);
					SoundEngine.PlaySound(SoundID.Item4);
				}
				_score0 = move[1];
				_score1 = move[2];
			}
			return true;
		case EndMessage:
			if (move.Length >= 2 && !_host && move[1] <= 1)
			{
				_result = move[1];
				TellResult();
			}
			return true;
		}
		return false;
	}

	private static string Name(int seat)
	{
		GameMatch match = Match;
		bool mine = match == null || seat == match.MySeat;
		string name = mine ? Main.LocalPlayer.name : match.OpponentName;
		return string.IsNullOrEmpty(name) ? IsaClient.Languages.L10n.T((seat == 0) ? "Blue" : "Red") : name;
	}

	private static void TellResult()
	{
		if (_toldResult || _result < 0)
		{
			return;
		}
		_toldResult = true;
		Banner(IsaClient.Languages.L10n.F("{0} wins!", Name(_result)), (_result == 0) ? HostColor : GuestColor);
		ClientChat.Info(IsaClient.Languages.L10n.F("Ping Pong: {0} wins {1} to {2}. {3} again for a rematch, {3} leave to stop, {3} clear removes the table.", Name(_result), Math.Max(_score0, _score1), Math.Min(_score0, _score1), Game.Command));
	}

	public List<byte[]> Tick(int mySeat, bool input)
	{
		List<byte[]> send = new List<byte[]>();
		double now = GameArt.Now;
		double dt = Math.Min(0.05, Math.Max(0.0, now - _last));
		_last = now;
		bool canInput = Main.hasFocus && !Main.drawingPlayerChat && !Main.editSign && !Main.editChest;
		KeyboardState keys = canInput ? Main.keyState : new KeyboardState();
		int dir = (keys.IsKeyDown(Keys.Down) ? 1 : 0) - (keys.IsKeyDown(Keys.Up) ? 1 : 0);
		if (_host)
		{
			if (_sendField && _field.Width > 0 && !VsBot)
			{
				_sendField = false;
				byte[] m = new byte[9];
				m[0] = FieldMessage;
				Array.Copy(BitConverter.GetBytes(_field.X), 0, m, 1, 4);
				Array.Copy(BitConverter.GetBytes(_field.Y), 0, m, 5, 4);
				send.Add(m);
				send.Add(new byte[] { ScoreMessage, 0, 0 });
			}
			if (_building || _blocks.Frozen || _result >= 0)
			{
				_serveAt = Math.Max(_serveAt, now + 1.2);
			}
			else
			{
				_hostPaddle = Clamp(_hostPaddle + dir * PaddleSpeed * dt);
				if (VsBot)
				{
					MoveBot(dt);
				}
				Step(dt, send);
			}
		}
		else if (_field.Width > 0)
		{
			_guestPaddle = Clamp(_guestPaddle + dir * PaddleSpeed * dt);
		}
		return send;
	}

	private static double Clamp(double top)
	{
		return Math.Max(0.0, Math.Min(Height - PaddleSize, top));
	}

	private static void MoveBot(double dt)
	{
		double speed = (Bot <= 0) ? 8.0 : ((Bot == 1) ? 12.5 : 18.0);
		double aim = Height / 2.0;
		if (_ballVX > 0.0)
		{
			aim = _ballY;
			if (Bot >= 2)
			{
				double t = (GuestColumn - _ballX) / _ballVX;
				double y = _ballY + _ballVY * t;
				double span = Height * 2.0;
				y = ((y % span) + span) % span;
				aim = (y > Height) ? span - y : y;
			}
		}
		double center = _guestPaddle + PaddleSize / 2.0;
		double delta = aim - center;
		if (Math.Abs(delta) > 0.4)
		{
			_guestPaddle = Clamp(_guestPaddle + Math.Sign(delta) * Math.Min(Math.Abs(delta), speed * dt));
		}
	}

	private static void Step(double dt, List<byte[]> send)
	{
		double now = GameArt.Now;
		if (_ballVX == 0.0)
		{
			if (now < _serveAt)
			{
				return;
			}
			double angle = (_rng.NextDouble() * 2.0 - 1.0) * 0.5;
			double sign = (_serveTo == 0) ? -1.0 : 1.0;
			_ballVX = sign * Speed * Math.Cos(angle);
			_ballVY = Speed * Math.Sin(angle);
			SoundEngine.PlaySound(SoundID.Item1);
		}
		(int Top, int Bottom) guest = GuestPaddle();
		double distance = Speed * dt;
		int steps = Math.Max(1, (int)Math.Ceiling(distance / 0.25));
		double h = dt / steps;
		for (int i = 0; i < steps; i++)
		{
			double nx = _ballX + _ballVX * h;
			double ny = _ballY + _ballVY * h;
			if (ny < 0.0 || ny >= Height)
			{
				_ballVY = -_ballVY;
				ny = _ballY;
				SoundEngine.PlaySound(SoundID.MenuTick, -1, -1, 1, 0.7f, 0.3f);
			}
			int row = (int)Math.Floor(ny);
			if (_ballVX < 0.0 && _ballX >= HostColumn + 1 && nx < HostColumn + 1)
			{
				int top = (int)Math.Round(_hostPaddle);
				if (row >= top - 1 && row <= top + PaddleSize)
				{
					Bounce(ny, top + PaddleSize / 2.0, 1.0);
					nx = HostColumn + 1.0;
				}
			}
			else if (_ballVX > 0.0 && _ballX < GuestColumn && nx >= GuestColumn && guest.Top >= 0)
			{
				if (row >= guest.Top - 1 && row <= guest.Bottom + 1)
				{
					Bounce(ny, (guest.Top + guest.Bottom + 1) / 2.0, -1.0);
					nx = GuestColumn - 0.001;
				}
			}
			_ballX = nx;
			_ballY = ny;
			if (_ballX < 0.0 || _ballX >= Width)
			{
				Scored((_ballX < 0.0) ? 1 : 0, send);
				return;
			}
		}
	}

	private static void Bounce(double y, double center, double sign)
	{
		_hits++;
		double rel = Math.Max(-1.0, Math.Min(1.0, (y - center) / (PaddleSize / 2.0 + 0.5)));
		double angle = rel * 1.0 + (_rng.NextDouble() - 0.5) * 0.08;
		_ballVX = sign * Speed * Math.Cos(angle);
		_ballVY = Speed * Math.Sin(angle);
		Main.musicPitch = (float)(rel * 0.4);
		SoundEngine.PlaySound(SoundID.Item35);
	}

	private static void Scored(int seat, List<byte[]> send)
	{
		if (seat == 0)
		{
			_score0++;
		}
		else
		{
			_score1++;
		}
		_serveTo = 1 - seat;
		_hits = 0;
		Banner(IsaClient.Languages.L10n.F("Point for {0}", Name(seat)), (seat == 0) ? HostColor : GuestColor);
		SoundEngine.PlaySound(SoundID.Item4);
		Vector2 at = new Vector2((_field.X + ((seat == 0) ? Width - 3 : 3)) * 16f, (_field.Y + Height / 2f) * 16f);
		try
		{
			ParticleOrchestrator.BroadcastOrRequestParticleSpawn((seat == 0) ? ParticleOrchestraType.StardustPunch : ParticleOrchestraType.Keybrand, new ParticleOrchestraSettings { PositionInWorld = at, MovementVector = Vector2.Zero });
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
		send.Add(new byte[] { ScoreMessage, (byte)_score0, (byte)_score1 });
		Center();
		if (_score0 >= Target || _score1 >= Target)
		{
			_result = (_score0 >= Target) ? 0 : 1;
			_ballX = -100.0;
			send.Add(new byte[] { EndMessage, (byte)_result });
			TellResult();
		}
	}

	private static (int Top, int Bottom) GuestPaddle()
	{
		if (VsBot)
		{
			int top = (int)Math.Round(_guestPaddle);
			return (top, top + PaddleSize - 1);
		}
		int bestTop = -1;
		int bestBottom = -1;
		int runTop = -1;
		for (int y = 0; y <= Height; y++)
		{
			bool on = y < Height && WorldType(GuestColumn, y) == GuestTile;
			if (on && runTop < 0)
			{
				runTop = y;
			}
			else if (!on && runTop >= 0)
			{
				if (bestTop < 0 || y - runTop > bestBottom - bestTop + 1)
				{
					bestTop = runTop;
					bestBottom = y - 1;
				}
				runTop = -1;
			}
		}
		return (bestTop, bestBottom);
	}

	private static int WorldType(int x, int y)
	{
		Tile tile = Main.tile[_field.X + x, _field.Y + y];
		return (tile != null && tile.active()) ? tile.type : -1;
	}

	#region The world

	public static void Update()
	{
		if (Main.gameMenu)
		{
			if (_field.Width > 0)
			{
				_field = Rectangle.Empty;
				_blocks.Clear();
			}
			return;
		}
		_blocks.Send();
		if (_field.Width == 0 || Match == null)
		{
			return;
		}
		if (_host && _building && _synced && _blocks.Count == 0)
		{
			_building = false;
			_teleportAt = GameArt.Now;
		}
		if (_teleportAt >= 0.0 && GameArt.Now >= _teleportAt && !_building)
		{
			_teleportAt = -1.0;
			bool left = _host;
			TeleportTools.TeleportToTile(_field.X + (left ? -4 : Width + 3), _field.Y + Height);
			Main.LocalPlayer.direction = left ? 1 : -1;
			SoundEngine.PlaySound(SoundID.Item6);
		}
		if (_blocks.Count > 0)
		{
			return;
		}
		if (_host)
		{
			SyncHost();
			_synced = true;
		}
		else
		{
			SyncGuest();
		}
	}

	private static bool OnLedge(int x)
	{
		return (x >= -Ledge && x <= -2) || (x >= Width + 1 && x <= Width + Ledge - 1);
	}

	private static int Desired(int x, int y)
	{
		if (x < -1 || x > Width)
		{
			if (!OnLedge(x))
			{
				return Skip;
			}
			if (y == Height)
			{
				return WallTile;
			}
			return (y >= Height - 3 && y < Height) ? -1 : Skip;
		}
		if (y < 0 || y >= Height)
		{
			return WallTile;
		}
		if (x < 0 || x >= Width)
		{
			return GoalTile;
		}
		if (_building)
		{
			return -1;
		}
		if (Live && (int)Math.Floor(_ballX) == x && (int)Math.Floor(_ballY) == y && _ballX >= 0.0)
		{
			return BallTile;
		}
		if (x == HostColumn)
		{
			int top = (int)Math.Round(_hostPaddle);
			return (y >= top && y < top + PaddleSize) ? HostTile : -1;
		}
		if (x == GuestColumn)
		{
			int top = (int)Math.Round(_guestPaddle);
			return (VsBot && y >= top && y < top + PaddleSize) ? GuestTile : -1;
		}
		if (x == Width / 2 && y % 2 == 0)
		{
			return NetTile;
		}
		return -1;
	}

	private static void SyncHost()
	{
		bool guestOwned = !VsBot && !_building;
		for (int y = -1; y <= Height; y++)
		{
			for (int x = -Ledge; x <= Width + Ledge - 1; x++)
			{
				int want = Desired(x, y);
				if (want == Skip)
				{
					continue;
				}
				int have = WorldType(x, y);
				if (guestOwned && x == GuestColumn && y >= 0 && y < Height)
				{
					if (want == BallTile && have < 0)
					{
						Place(x, y, BallTile);
					}
					else if (want != BallTile && have == BallTile)
					{
						_blocks.Remove(_field.X + x, _field.Y + y);
					}
					continue;
				}
				if (want == have)
				{
					continue;
				}
				if (want < 0)
				{
					_blocks.Remove(_field.X + x, _field.Y + y);
				}
				else
				{
					Place(x, y, (ushort)want);
				}
			}
		}
	}

	private static void SyncGuest()
	{
		int top = (int)Math.Round(_guestPaddle);
		bool show = Match != null && (Match.State == MatchState.Playing || Match.State == MatchState.Over);
		for (int y = 0; y < Height; y++)
		{
			bool want = show && y >= top && y < top + PaddleSize;
			int have = WorldType(GuestColumn, y);
			if (want && have != GuestTile)
			{
				Place(GuestColumn, y, GuestTile);
			}
			else if (!want && have == GuestTile)
			{
				_blocks.Remove(_field.X + GuestColumn, _field.Y + y);
			}
		}
	}

	private static void Place(int x, int y, ushort type)
	{
		_blocks.Place(_field.X + x, _field.Y + y, type, ItemOf[type]);
	}

	public static void Clear()
	{
		if (_field.Width == 0)
		{
			ClientChat.Error("Ping Pong: there's no table of yours here.");
			return;
		}
		Rectangle field = _field;
		GameLobby.CancelInvite(quiet: true);
		GameLobby.LeaveMatch();
		_blocks.Clear();
		int count = 0;
		for (int y = -1; y <= Height; y++)
		{
			for (int x = -Ledge; x <= Width + Ledge - 1; x++)
			{
				int type = WorldType(x, y);
				if (type >= 0 && ItemOf.ContainsKey((ushort)type))
				{
					_blocks.Remove(field.X + x, field.Y + y);
					count++;
				}
			}
		}
		ClientChat.Info(IsaClient.Languages.L10n.F("Ping Pong: removing the table ({0} blocks).", count));
		_field = Rectangle.Empty;
		_building = false;
		_host = false;
	}

	#endregion

	#region Drawing

	public static void DrawWorld(SpriteBatch sb)
	{
		if (_field.Width == 0 || Main.gameMenu || Match == null)
		{
			return;
		}
		try
		{
			Vector2 origin = new Vector2((_field.X - 1) * 16f, (_field.Y - 1) * 16f) - Main.screenPosition;
			float boxW = (Width + 2) * 16f;
			float boxH = (Height + 2) * 16f;
			if (origin.X > Main.screenWidth + 300 || origin.Y > Main.screenHeight + 300 || origin.X + boxW < -300 || origin.Y + boxH < -300)
			{
				return;
			}
			var font = FontAssets.DeathText.Value;
			float flash = GameArt.Clamp01(1.0 - (GameArt.Now - _bannerAt) / 0.5);
			float scale = 0.9f + 0.15f * flash;
			string left = _score0.ToString();
			string right = _score1.ToString();
			Vector2 ls = font.MeasureString(left) * scale;
			float mid = origin.X + boxW / 2f;
			float top = origin.Y - ls.Y - 6f;
			Utils.DrawBorderStringBig(sb, left, new Vector2(mid - 22f - ls.X, top), HostColor, scale);
			Utils.DrawBorderStringBig(sb, right, new Vector2(mid + 22f, top), GuestColor, scale);
			Vector2 dash = font.MeasureString("-") * 0.7f;
			Utils.DrawBorderStringBig(sb, "-", new Vector2(mid - dash.X / 2f, top + ls.Y * 0.18f), Color.White * 0.7f, 0.7f);
			Utils.DrawBorderString(sb, Name(0), origin + new Vector2(6f, -24f), HostColor, 0.95f);
			string guestName = Name(1);
			Vector2 gs = FontAssets.MouseText.Value.MeasureString(guestName) * 0.95f;
			Utils.DrawBorderString(sb, guestName, origin + new Vector2(boxW - 6f - gs.X, -24f), GuestColor, 0.95f);
			string goal = IsaClient.Languages.L10n.F("First to {0}", Target);
			Vector2 gls = FontAssets.MouseText.Value.MeasureString(goal) * 0.7f;
			Utils.DrawBorderString(sb, goal, new Vector2(mid - gls.X / 2f, origin.Y + boxH + 6f), Color.White * 0.75f, 0.7f);
			string message = null;
			Color color = Color.White;
			double age = GameArt.Now - _bannerAt;
			if (_result >= 0)
			{
				message = IsaClient.Languages.L10n.F("{0} wins!", Name(_result));
				color = (_result == 0) ? HostColor : GuestColor;
			}
			else if (_banner != null && age < 2.0)
			{
				message = _banner;
				color = _bannerColor * (float)Math.Min(1.0, (2.0 - age) * 2.0);
			}
			else if (GameArt.Now - _startedAt < 9.0 && _hits == 0)
			{
				message = IsaClient.Languages.L10n.T("Up and Down move your paddle");
				color = Color.White * (0.55f + 0.45f * GameArt.Pulse(1.4));
			}
			if (message != null)
			{
				float s = 1f;
				Vector2 ms = FontAssets.MouseText.Value.MeasureString(message) * s;
				Utils.DrawBorderString(sb, message, new Vector2(mid - ms.X / 2f, origin.Y + boxH * 0.7f), color, s);
			}
		}
		catch (Exception ex)
		{
			ClientLog.LogOnce(ex);
		}
	}

	public byte[] Draw(SpriteBatch sb, Rectangle area, int mySeat, bool canMove)
	{
		return null;
	}

	public Func<byte[]> Think(int level)
	{
		return null;
	}

	public string SeatName(int seat)
	{
		return IsaClient.Languages.L10n.T((seat == 0) ? "Blue" : "Red");
	}

	public void DrawSeat(SpriteBatch sb, Rectangle area, int seat)
	{
	}

	public void DrawSeatExtras(SpriteBatch sb, Rectangle area, int seat)
	{
	}

	public int SideWidth => 0;

	public void DrawSide(SpriteBatch sb, Rectangle area)
	{
	}

	public string Note => null;

	#endregion
}
