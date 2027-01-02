using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;

namespace IsaClient.Loadouts;

public static class LoadoutArt
{
	private const int Width = 19;

	private const int Height = 17;

	public enum Look
	{
		Gray,
		Violet,
		Outline
	}

	private static readonly string[][] Poses =
	{
		new[]
		{
			".............",
			".....ooo.....",
			".oo.ollmo.oo.",
			"ollolllmmollo",
			"olmollmmmolmo",
			".olmommmomlo.",
			"..olmllmlmo..",
			"...ollmlmo...",
			"...ommmmmo...",
			"..osmmmmmso..",
			"..ollmsmllo..",
			".ollmo.ollmo.",
			".ommo...ommo.",
			"..oo.....oo.."
		},
		new[]
		{
			".............",
			".....ooo..oo.",
			"....ollmoollo",
			"...olllmmolmo",
			"...ollmmmolmo",
			"..oosmmmolmo.",
			".ollosmsllmo.",
			"ollllllmllo..",
			"olmommlmmo...",
			"osmommmmmo...",
			".ooollsllo...",
			"...ollollo...",
			"...ommommo...",
			"....oo.oo...."
		},
		new[]
		{
			".............",
			".....ooo.....",
			"....ollmo....",
			"...olllmmo...",
			"...ollmmmo...",
			"...osmmmso...",
			"..ooosmsooo..",
			".ollllmllmmo.",
			"olmollmlmoomo",
			"ommosmmmsommo",
			".olmllsllmo..",
			"..ooolollooo.",
			"...ommommo...",
			"....oo.oo...."
		},
		new[]
		{
			".............",
			"......ooo....",
			".....ollmo...",
			"....olllmmo..",
			"....ollmmmo..",
			".oo.osmmmso..",
			"ollooosmsooo.",
			"olmllllmllllo",
			".osmmllmmmmmo",
			"..ooommmmooo.",
			"...olllmlloo.",
			"..ollmoosllmo",
			"..ommo..oommo",
			"...oo.....oo."
		}
	};

	private static readonly string[] Plus =
	{
		".............",
		"....ooooo....",
		"..oovvvvvoo..",
		"..ovvvlvvvo..",
		".ovvvvlvvvvo.",
		".ovvvvlvvvvo.",
		".ovlllllllvo.",
		".ovvvvlvvvvo.",
		".ovvvvlvvvvo.",
		"..ovvvlvvvo..",
		"..oovvvvvoo..",
		"....ooooo...."
	};

	private static readonly string[] Infinity =
	{
		"ooooooooo",
		"okwwkwwko",
		"owkkwkkwo",
		"okggkggko",
		"ooooooooo"
	};

	private static readonly string[] Digits = { "www/wkw/wkw/wkw/ggg", "kwk/wwk/kwk/kwk/ggg", "www/kkw/www/wkk/ggg", "www/kkw/kww/kkw/ggg", "wkw/wkw/www/kkw/kkg", "www/wkk/www/kkw/ggg", "www/wkk/www/wkw/ggg", "www/kkw/kwk/kwk/kgk", "www/wkw/www/wkw/ggg", "www/wkw/www/kkw/ggg" };

	private static readonly Dictionary<string, Texture2D> _made = new Dictionary<string, Texture2D>();

	public static Texture2D Infinite(Look look)
	{
		return Get("infinity", look, Poses[0], Infinity);
	}

	public static Texture2D Numbered(int number, Look look)
	{
		return Get("n" + number, look, Poses[(number - 1) % (Poses.Length - 1) + 1], Plate(number));
	}

	public static Texture2D Add(Look look)
	{
		return Get("plus", look, Plus, null);
	}

	private static string[] Plate(int number)
	{
		string[][] digits = number.ToString().Select(c => Digits[c - '0'].Split('/')).ToArray();
		List<string> rows = new List<string>();
		for (int row = 0; row < digits[0].Length; row++)
		{
			rows.Add("o" + string.Join("k", digits.Select(d => d[row])) + "o");
		}
		string edge = new string('o', rows[0].Length);
		rows.Insert(0, edge);
		rows.Add(edge);
		return rows.ToArray();
	}

	private static Color Figure(char c, Look look)
	{
		if (look == Look.Gray)
		{
			return c switch
			{
				'o' => new Color(50, 50, 50),
				'l' => new Color(217, 217, 217),
				'm' => new Color(147, 147, 147),
				_ => new Color(97, 97, 97)
			};
		}
		return c switch
		{
			'o' => new Color(54, 32, 92),
			'l' => new Color(224, 196, 255),
			'm' => new Color(162, 98, 232),
			_ => new Color(112, 62, 176)
		};
	}

	private static Color Badge(char c)
	{
		return c switch
		{
			'w' => new Color(231, 231, 231),
			'g' => new Color(147, 147, 147),
			_ => new Color(39, 39, 39)
		};
	}

	private static Texture2D Get(string name, Look look, string[] figure, string[] badge)
	{
		string key = name + look;
		if (_made.TryGetValue(key, out Texture2D made) && !made.IsDisposed)
		{
			return made;
		}
		Color[,] cells = new Color[Width, Height];
		for (int y = 0; y < figure.Length; y++)
		{
			for (int x = 0; x < figure[y].Length; x++)
			{
				if (figure[y][x] != '.')
				{
					cells[x + 1, y + 1] = Figure(figure[y][x], look);
				}
			}
		}
		for (int y = 0; badge != null && y < badge.Length; y++)
		{
			for (int x = 0; x < badge[y].Length; x++)
			{
				cells[Width - 1 - badge[y].Length + x, y + 1] = Badge(badge[y][x]);
			}
		}
		if (look == Look.Outline)
		{
			cells = Around(cells);
		}
		Color[] pixels = new Color[Width * 2 * Height * 2];
		for (int i = 0; i < pixels.Length; i++)
		{
			pixels[i] = cells[i % (Width * 2) / 2, i / (Width * 2) / 2];
		}
		made = new Texture2D(Main.instance.GraphicsDevice, Width * 2, Height * 2);
		made.SetData(pixels);
		_made[key] = made;
		return made;
	}

	private static Color[,] Around(Color[,] cells)
	{
		Color[,] edge = new Color[Width, Height];
		bool Filled(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && cells[x, y].A > 0;
		for (int x = 0; x < Width; x++)
		{
			for (int y = 0; y < Height; y++)
			{
				if (!Filled(x, y) && (Filled(x - 1, y) || Filled(x + 1, y) || Filled(x, y - 1) || Filled(x, y + 1)))
				{
					edge[x, y] = Color.White;
				}
			}
		}
		return edge;
	}
}
