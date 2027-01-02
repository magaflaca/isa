using System;
using IsaClient.Core;
using IsaClient.Gameplay;
using IsaClient.Languages;
using IsaClient.Networking;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.GameInput;
using Terraria.UI;

namespace IsaClient.Loadouts;

public static partial class InfiniteLoadouts
{
	private const int ButtonSize = 32;

	private const int Step = 36;

	private const int Cell = 30;

	private const int CellStep = 33;

	private static readonly int[] RowContexts = { 8, 9, 12 };

	private static readonly Color PanelColor = new Color(54, 32, 92) * 0.85f;

	private static readonly Color Soft = new Color(206, 176, 255);

	private static bool _open;

	private static float _unfold;

	private static int _scroll;

	private static int _wheel;

	private static bool _overList;

	private static string _hovered;

	private static int _preview = -1;

	private static int _previewY;

	private static Player _model;

	private static EquipmentLoadout _modelOf;

	private static Player _modelFrom;

	public static void TakeWheel()
	{
		if (_overList && PlayerInput.ScrollWheelDelta != 0)
		{
			_wheel = PlayerInput.ScrollWheelDelta;
			PlayerInput.ScrollWheelDelta = 0;
			PlayerInput.ScrollWheelDeltaForUI = 0;
		}
		_overList = false;
	}

	public static void DrawButton(SpriteBatch sb, int x, int y, int bottom)
	{
		_preview = -1;
		bool worn = IsWorn;
		if (!(Enabled && !ServerModes.CheatsBlocked) && !worn)
		{
			_open = false;
			_unfold = 0f;
			return;
		}
		LoadoutSet set = Active;
		string hovered = null;
		if (Button(sb, "main", new Rectangle(x, y, ButtonSize, ButtonSize), l => LoadoutArt.Infinite(l), worn, 1f, ref hovered))
		{
			_open = !_open;
			SoundEngine.PlaySound(_open ? 10 : 11);
		}
		if (hovered != null)
		{
			Main.instance.MouseText(L10n.T("Infinite loadouts") + "\n" + (WhyNot() is string why ? L10n.T(why) : L10n.T(_open ? "Click to fold them" : "Click to see them")));
			Main.mouseText = true;
		}
		_unfold = MathHelper.Clamp(_unfold + (_open ? 0.1f : -0.14f), 0f, 1f);
		if (_unfold > 0f)
		{
			DrawList(sb, set, x, y, bottom, ref hovered);
		}
		if (hovered != _hovered && hovered != null)
		{
			SoundEngine.PlaySound(12);
		}
		_hovered = hovered;
	}

	private static void DrawList(SpriteBatch sb, LoadoutSet set, int x, int y, int bottom, ref string hovered)
	{
		float ease = 1f - (float)Math.Pow(1f - _unfold, 3.0);
		int count = set.Extras.Count;
		int rows = Math.Max(2, (Math.Min(bottom, Main.screenHeight - 8) - y - Step) / Step);
		int shown = Math.Min(rows, count + 1);
		_scroll = Utils.Clamp(_scroll, 0, count + 1 - shown);
		Rectangle column = new Rectangle(x - 2, y + Step - 2, ButtonSize + 4, (int)(shown * Step * ease));
		if (column.Contains(Main.MouseScreen.ToPoint()) && !PlayerInput.IgnoreMouseInterface)
		{
			Main.LocalPlayer.mouseInterface = true;
			_overList = _open && Main.playerInventory;
			_scroll = Utils.Clamp(_scroll - Math.Sign(_wheel), 0, count + 1 - shown);
			_wheel = 0;
		}
		Utils.DrawInvBG(sb, column, PanelColor * ease);
		for (int row = 0; row < shown; row++)
		{
			int index = row + _scroll;
			Rectangle area = new Rectangle(x, y + (int)((row + 1) * Step * ease), ButtonSize, ButtonSize);
			bool usable = _open && _unfold > 0.8f;
			if (index == count)
			{
				if (Button(sb, "add", area, l => LoadoutArt.Add(l), lit: true, ease, ref hovered, usable))
				{
					AddClicked(set);
				}
				if (hovered == "add")
				{
					Main.instance.MouseText(L10n.T("New loadout") + "\n" + L10n.T("Starts empty: put on what you want in it"));
					Main.mouseText = true;
				}
				continue;
			}
			int number = index + 1;
			if (Button(sb, "n" + number, area, l => LoadoutArt.Numbered(number, l), index == set.Worn, ease, ref hovered, usable))
			{
				WearClicked(set, index);
			}
			if (hovered == "n" + number)
			{
				_preview = index;
				_previewY = area.Y;
			}
		}
		if (_scroll > 0)
		{
			Arrow(sb, column.Center.X, column.Y + 1, up: true, ease);
		}
		if (_scroll < count + 1 - shown)
		{
			Arrow(sb, column.Center.X, column.Bottom - 5, up: false, ease);
		}
	}

	private static bool Button(SpriteBatch sb, string id, Rectangle area, Func<LoadoutArt.Look, Texture2D> art, bool lit, float alpha, ref string hovered, bool usable = true)
	{
		Texture2D texture = art(lit ? LoadoutArt.Look.Violet : LoadoutArt.Look.Gray);
		Vector2 center = area.Center.ToVector2();
		sb.Draw(texture, center, null, Color.White * alpha, 0f, texture.Size() / 2f, 1f, SpriteEffects.None, 0f);
		if (!usable || !area.Contains(Main.MouseScreen.ToPoint()) || PlayerInput.IgnoreMouseInterface)
		{
			return false;
		}
		hovered = id;
		Main.LocalPlayer.mouseInterface = true;
		sb.Draw(art(LoadoutArt.Look.Outline), center, null, Main.OurFavoriteColor * alpha, 0f, texture.Size() / 2f, 1f, SpriteEffects.None, 0f);
		if (!Main.mouseLeft || !Main.mouseLeftRelease)
		{
			return false;
		}
		Main.mouseLeftRelease = false;
		return true;
	}

	private static void Arrow(SpriteBatch sb, int x, int y, bool up, float alpha)
	{
		for (int i = 0; i < 4; i++)
		{
			int half = up ? (i + 1) : (4 - i);
			sb.Draw(TextureAssets.MagicPixel.Value, new Rectangle(x - half, y + i, half * 2, 1), new Rectangle(0, 0, 1, 1), Soft * alpha);
		}
	}

	private static void WearClicked(LoadoutSet set, int index)
	{
		if (WhyNot() is string why)
		{
			ClientChat.Error(why);
			return;
		}
		if (index == set.Worn)
		{
			Main.LocalPlayer.TrySwitchingLoadout(Main.LocalPlayer.CurrentLoadoutIndex);
			return;
		}
		Wear(index);
	}

	private static void AddClicked(LoadoutSet set)
	{
		if (WhyNot() is string why)
		{
			ClientChat.Error(why);
			return;
		}
		if (set.Worn >= 0 && !LoadoutItems.Any(LoadoutItems.WornBy(Main.LocalPlayer)))
		{
			ClientChat.Info("The loadout you are wearing is still empty: use it first.");
			return;
		}
		WearNew();
	}

	public static void DrawPreview(SpriteBatch sb)
	{
		LoadoutSet set = (_preview >= 0) ? Active : null;
		if (set == null || _preview >= set.Extras.Count)
		{
			_model = null;
			_modelOf = null;
			return;
		}
		bool worn = _preview == set.Worn;
		Player player = Main.LocalPlayer;
		EquipmentLoadout loadout = worn ? LoadoutItems.WornBy(player) : set.Extras[_preview];
		int slots = 8 + (player.CanDemonHeartAccessoryBeShown() ? 1 : 0) + (player.CanMasterModeAccessoryBeShown() ? 1 : 0);
		int width = 78 + slots * CellStep + 8;
		int height = 32 + 3 * CellStep + 8;
		Rectangle panel = new Rectangle(Main.screenWidth - 52 - width, Utils.Clamp(_previewY - 8, 8, Main.screenHeight - height - 8), width, height);
		Utils.DrawInvBG(sb, panel, PanelColor);
		Utils.DrawBorderString(sb, L10n.F("Infinite loadout {0}", _preview + 1), new Vector2(panel.X + 12, panel.Y + 7), Color.White, 0.85f);
		Utils.DrawBorderString(sb, L10n.T(worn ? "Worn: click to take it off" : "Click to wear it"), new Vector2(panel.Right - 12, panel.Y + 9), Soft, 0.7f, 1f);
		DrawModel(sb, player, loadout, set.Extras[_preview], new Rectangle(panel.X + 10, panel.Y + 32, 58, 3 * CellStep));
		for (int row = 0; row < RowContexts.Length; row++)
		{
			ItemSlot.TryGetSlotColor(ColorIndex, RowContexts[row], out Color color);
			for (int slot = 0; slot < slots; slot++)
			{
				int real = (slot == 8 && !player.CanDemonHeartAccessoryBeShown()) ? 9 : slot;
				Item item = (row == 2) ? loadout.Dye[real] : loadout.Armor[real + row * 10];
				Vector2 at = new Vector2(panel.X + 78 + slot * CellStep, panel.Y + 32 + row * CellStep);
				Texture2D back = TextureAssets.InventoryBack13.Value;
				sb.Draw(back, at, null, color * 0.9f, 0f, Vector2.Zero, (float)Cell / back.Width, SpriteEffects.None, 0f);
				if (!item.IsAir)
				{
					ItemSlot.DrawItemIcon(item, RowContexts[row], sb, at + new Vector2(Cell / 2f), 0.8f, 22f, Color.White);
				}
			}
		}
	}

	private static void DrawModel(SpriteBatch sb, Player player, EquipmentLoadout loadout, EquipmentLoadout stored, Rectangle box)
	{
		try
		{
			if (_model == null || _modelOf != stored || _modelFrom != player)
			{
				_model = player.SafeSerializedClone();
				_modelOf = stored;
				_modelFrom = player;
			}
			Player model = _model;
			model.armor = loadout.Armor;
			model.dye = loadout.Dye;
			model.hideVisibleAccessory = loadout.Hide;
			model.isaAlwaysLit = true;
			model.socialIgnoreLight = true;
			model.direction = 1;
			model.gravDir = 1f;
			model.ResetEffects();
			model.ResetVisibleAccessories();
			model.UpdateMiscCounter();
			model.UpdateDyes();
			model.PlayerFrame();
			model.bodyFrame.Y = (model.legFrame.Y = (model.headFrame.Y = 0));
			model.isaAlwaysLit = true;
			model.inventory[model.selectedItem] = new Item();
			sb.End();
			sb.Begin(SpriteSortMode.Immediate, BlendState.AlphaBlend, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
			Vector2 at = new Vector2(box.Center.X - model.width / 2f, box.Center.Y - model.height / 2f);
			Main.PlayerRenderer.DrawPlayer(Main.Camera, model, at + Main.screenPosition, 0f, Vector2.Zero, 0f, 1.3f);
		}
		catch (Exception ex)
		{
			ClientLog.LogException(ex);
		}
		finally
		{
			sb.End();
			sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, Main.SamplerStateForCursor, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.UIScaleMatrix);
		}
	}
}
