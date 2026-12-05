using System.Collections.Generic;

namespace ARBingo
{
    /// <summary>Pure 75-ball bingo rules. Same seed → same card on every device.</summary>
    public static class BingoRules
    {
        public const int Size = 5;
        public const int CellCount = Size * Size;
        public const int MaxNumber = 75;
        public const int FreeIndex = 12; // centre square
        public const string Letters = "TRUMP";

        /// <summary>Card as 25 numbers, row-major (index = row * 5 + column). The free centre is 0.</summary>
        public static int[] GenerateCard(int seed)
        {
            var rng = new System.Random(seed);
            var card = new int[CellCount];
            for (int col = 0; col < Size; col++)
            {
                // Column B = 1–15, I = 16–30, N = 31–45, G = 46–60, O = 61–75.
                var pool = new List<int>(15);
                for (int n = 1; n <= 15; n++) pool.Add(col * 15 + n);
                for (int row = 0; row < Size; row++)
                {
                    int pick = rng.Next(pool.Count);
                    card[row * Size + col] = pool[pick];
                    pool.RemoveAt(pick);
                }
            }
            card[FreeIndex] = 0;
            return card;
        }

        public static string Label(int number) =>
            number <= 0 ? "FREE" : $"{Letters[(number - 1) / 15]}-{number}";

        public static bool IsCovered(int[] card, int index, ICollection<int> called) =>
            index == FreeIndex || called.Contains(card[index]);

        /// <summary>True when any row, column or diagonal is fully covered by called numbers.</summary>
        public static bool HasBingo(int[] card, ICollection<int> called)
        {
            for (int i = 0; i < Size; i++)
            {
                bool row = true, col = true;
                for (int j = 0; j < Size; j++)
                {
                    row &= IsCovered(card, i * Size + j, called);
                    col &= IsCovered(card, j * Size + i, called);
                }
                if (row || col) return true;
            }
            bool d1 = true, d2 = true;
            for (int i = 0; i < Size; i++)
            {
                d1 &= IsCovered(card, i * Size + i, called);
                d2 &= IsCovered(card, i * Size + (Size - 1 - i), called);
            }
            return d1 || d2;
        }
    }
}
