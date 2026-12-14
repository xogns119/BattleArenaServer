using System;
using System.Collections.Generic;

namespace MazeShared
{
    public struct Cell
    {
        public int X;
        public int Y;
        public Cell(int x, int y) { X = x; Y = y; }
    }

    public struct EnemySpawn
    {
        public int X;
        public int Y;
        public int Dx;
        public int Dy;
    }

    public class MazeMap
    {
        public const char WALL   = '#';
        public const char FLOOR  = ' ';
        public const char SPIKE  = '^';
        public const char EXIT   = 'E';
        public const char SWITCH = 'S';
        public const char DOOR   = 'D';

        public int Width  { get; }
        public int Height { get; }
        public string[] Source { get; }

        public readonly List<Cell> StartsA = new List<Cell>();
        public readonly List<Cell> StartsB = new List<Cell>();
        public readonly List<Cell> Coins   = new List<Cell>();
        public readonly List<EnemySpawn> Enemies = new List<EnemySpawn>();

        private readonly char[,] _tiles;

        public MazeMap(string[] rows)
        {
            Source = rows;
            Height = rows.Length;
            Width  = rows.Length > 0 ? rows[0].Length : 0;
            _tiles = new char[Width, Height];

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    char c = x < rows[y].Length ? rows[y][x] : WALL;
                    char tile = c;

                    switch (c)
                    {
                        case 'a': StartsA.Add(new Cell(x, y)); tile = FLOOR; break;
                        case 'b': StartsB.Add(new Cell(x, y)); tile = FLOOR; break;
                        case 'o': Coins.Add(new Cell(x, y));   tile = FLOOR; break;
                        case 'H': Enemies.Add(new EnemySpawn { X = x, Y = y, Dx = 1, Dy = 0 }); tile = FLOOR; break;
                        case 'V': Enemies.Add(new EnemySpawn { X = x, Y = y, Dx = 0, Dy = 1 }); tile = FLOOR; break;
                    }

                    _tiles[x, y] = tile;
                }
            }
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public char TileAt(int x, int y) => InBounds(x, y) ? _tiles[x, y] : WALL;

        public bool CanEnter(int x, int y, bool doorOpen)
        {
            char t = TileAt(x, y);
            if (t == WALL) return false;
            if (t == DOOR && !doorOpen) return false;
            return true;
        }

        public bool EnemyCanEnter(int x, int y) => TileAt(x, y) == FLOOR;

        public static bool IsValidDirection(int dx, int dy)
        {
            return (Math.Abs(dx) + Math.Abs(dy)) == 1;
        }

        public bool Step(ref int x, ref int y, int dx, int dy, bool doorOpen)
        {
            if (!IsValidDirection(dx, dy)) return false;

            int nx = x + dx;
            int ny = y + dy;
            if (!CanEnter(nx, ny, doorOpen)) return false;

            x = nx;
            y = ny;
            return true;
        }
    }

    public static class Stages
    {
        public static readonly string[] Names =
        {
            "1스테이지 · 첫 번째 미로",
            "2스테이지 · 순찰하는 장애물",
            "3스테이지 · 함께 여는 문",
        };

        public static readonly string[][] Maps =
        {
            new[]
            {
                "###############################",
                "#a    #     o     #     o    b#",
                "# ### # ######### # ####### # #",
                "# #o  #     #     #       # # #",
                "# # ##### # # ##### ##### # # #",
                "#a#     # #   ^   # #o  # #b  #",
                "# ##### # ####### # # ### ### #",
                "#     # #     E     #   #     #",
                "##### # ##### ##### ### # #####",
                "#o    #   ^       ^   #      o#",
                "# ######### ####### ######### #",
                "#b     o                   a  #",
                "###############################",
            },
            new[]
            {
                "###############################",
                "#a  #      o      #   o     b #",
                "# # # ########### # ####### # #",
                "# #   #         # #       #   #",
                "# ##### H         ### ### #####",
                "#     #         #     # #     #",
                "### # #       V #  o  # # ### #",
                "#o  # #    o    ####### #   # #",
                "# ### #         #       ### # #",
                "#   # ##### #####   H       # #",
                "# # #     #   E #           #o#",
                "#b#   ^         #   o      a  #",
                "###############################",
            },
            new[]
            {
                "###############################",
                "#a            o              b#",
                "# #### # ########### # ###### #",
                "#    # #             #    o   #",
                "#### # #      S      #      ###",
                "#a     #######DDD#######     b#",
                "#        #         #          #",
                "#   ^    #    o    #    ^     #",
                "# ###### #         # ######## #",
                "#o       #    S  E #         o#",
                "###############################",
            },
        };

        public static int Count => Maps.Length;
    }
}

namespace MazeShared
{
    public static class TextUtil
    {
        public static int VisualWidth(char c)
        {
            return (c >= 0x1100 && c <= 0x11FF) || (c >= 0x2E80 && c <= 0xD7A3) || (c >= 0xFF01 && c <= 0xFF60) ? 2 : 1;
        }

        public static string PadVisual(string s, int width)
        {
            int w = 0;
            foreach (char c in s) w += VisualWidth(c);
            return s + new string(' ', Math.Max(0, width - w));
        }
    }
}
