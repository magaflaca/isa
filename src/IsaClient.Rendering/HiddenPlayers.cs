using IsaClient.Community;
using IsaClient.Core;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Terraria;

namespace IsaClient.Rendering;

public static class HiddenPlayers
{
	public const float MapAlpha = 0.6f;

	private const int GhostAlpha = 110;

	private const int MovingTicks = 900;

	[Setting("SeeDeadPlayers", Remembered = true)]
	public static bool SeeDead;

	private static readonly uint[] _movingUntil = new uint[256];

	private static readonly Vector2[] _deadPosition = new Vector2[256];

	private static readonly bool[] _knownDead = new bool[256];

	private static bool _dead;

	private static int _immuneAlpha;

	private static bool IsOther(Player player)
	{
		return !Main.gameMenu && player.active && player.whoAmI >= 0 && player.whoAmI < 255 && player.whoAmI != Main.myPlayer && ReferenceEquals(Main.player[player.whoAmI], player);
	}

	public static bool ShowsInvisible(Player player)
	{
		return (WorldView.SeeInvisPlayers || PlayerListPanel.PlayerTracker) && IsOther(player);
	}

	public static bool ShowsDead(Player player)
	{
		return SeeDead && player.dead && !player.ghost && IsOther(player);
	}

	public static bool HidesDead(Player player)
	{
		return player.dead && !ShowsDead(player);
	}

	public static float MapOpacity(Player player)
	{
		return (ShowsDead(player) || VanishDetection.IsVanished(player)) ? MapAlpha : 1f;
	}

	public static void OnControls(int slot)
	{
		if (slot < 0 || slot >= 255 || slot == Main.myPlayer)
		{
			return;
		}
		Player player = Main.player[slot];
		if (!player.dead)
		{
			_knownDead[slot] = false;
			_movingUntil[slot] = 0;
			return;
		}
		if (_knownDead[slot] && Vector2.Distance(_deadPosition[slot], player.position) > 2f)
		{
			_movingUntil[slot] = Main.GameUpdateCount + MovingTicks;
		}
		_knownDead[slot] = true;
		_deadPosition[slot] = player.position;
	}

	private static bool ShowsWhole(Player player)
	{
		return ShowsDead(player) && (player.immuneAlpha >= 255 || _movingUntil[player.whoAmI] > 0);
	}

	public static void OnDeadUpdate(Player player)
	{
		if (!ShowsWhole(player))
		{
			return;
		}
		player.headPosition = player.bodyPosition = player.legPosition = Vector2.Zero;
		player.headVelocity = player.bodyVelocity = player.legVelocity = Vector2.Zero;
		player.headRotation = player.bodyRotation = player.legRotation = 0f;
		player.netOffset = Vector2.Zero;
	}

	public static bool ActsAlive(Player player)
	{
		return ShowsDead(player) && _movingUntil[player.whoAmI] > Main.GameUpdateCount;
	}

	public static bool BeginDraw(Player player)
	{
		if (!IsOther(player))
		{
			return false;
		}
		WorldView.RevealInvisiblePlayer(player);
		if (!ShowsWhole(player) && (player.dead || !VanishDetection.IsVanished(player)))
		{
			return false;
		}
		_dead = player.dead;
		_immuneAlpha = player.immuneAlpha;
		player.dead = false;
		player.immuneAlpha = GhostAlpha;
		return true;
	}

	public static void EndDraw(Player player)
	{
		player.dead = _dead;
		player.immuneAlpha = _immuneAlpha;
	}

	internal static void SeeDeadCommand(CommandContext command)
	{
		SeeDead = !SeeDead;
		ClientChat.Info(SeeDead ? "You now see dead players." : "You no longer see dead players.");
	}
}
