using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ARBingo
{
    /// <summary>
    /// The 3D bingo card that lies flat on a real table. Builds itself from the local player's
    /// card seed; tapping a square marks it with a gold chip (local only).
    /// </summary>
    public class BingoCardView : MonoBehaviour
    {
        [SerializeField] Material cardMaterial;
        [SerializeField] Material squareMaterial;
        [SerializeField] Material headerMaterial;
        [SerializeField] Material chipMaterial;
        [Tooltip("Width of one square in metres.")]
        [SerializeField] float squareSize = 0.05f;
        [SerializeField] float gap = 0.006f;

        readonly GameObject[] m_Chips = new GameObject[BingoRules.CellCount];
        readonly Collider[] m_Squares = new Collider[BingoRules.CellCount];
        int[] m_Card;
        int m_Seed;
        Transform m_Root;

        public bool HasCard => m_Card != null;
        public int Seed => m_Seed;
        public int[] Numbers => m_Card;
        public bool IsMarked(int index) => m_Chips[index] != null && m_Chips[index].activeSelf;

        void Update()
        {
            var local = BingoPlayer.Local;
            int seed = local != null ? local.CardSeed.Value : 0;
            if (seed != m_Seed) Build(seed);
        }

        void Build(int seed)
        {
            m_Seed = seed;
            if (m_Root != null) Destroy(m_Root.gameObject);
            m_Card = null;
            if (seed == 0) return;

            m_Card = BingoRules.GenerateCard(seed);
            m_Root = new GameObject("Card").transform;
            m_Root.SetParent(transform, false);

            float step = squareSize + gap;
            float width = BingoRules.Size * step + gap;
            float depth = (BingoRules.Size + 1) * step + gap; // +1 row for the B-I-N-G-O header

            var board = Block("Board", m_Root, new Vector3(0, 0.004f, 0), new Vector3(width, 0.008f, depth), cardMaterial);
            Destroy(board.GetComponent<Collider>());

            // Row 0 is the far edge from the player; the header sits beyond it.
            float Z(int row) => (depth / 2f) - gap - step * (row + 1) - squareSize / 2f;
            float X(int col) => -width / 2f + gap + step * col + squareSize / 2f;

            for (int col = 0; col < BingoRules.Size; col++)
            {
                var header = Block($"Header {BingoRules.Letters[col]}", m_Root,
                    new Vector3(X(col), 0.011f, Z(-1)), new Vector3(squareSize, 0.006f, squareSize), headerMaterial);
                Destroy(header.GetComponent<Collider>());
                Label(header.transform, BingoRules.Letters[col].ToString(), Color.white);
            }

            for (int i = 0; i < BingoRules.CellCount; i++)
            {
                int row = i / BingoRules.Size, col = i % BingoRules.Size;
                var sq = Block($"Square {i}", m_Root, new Vector3(X(col), 0.011f, Z(row)),
                    new Vector3(squareSize, 0.006f, squareSize), squareMaterial);
                m_Squares[i] = sq.GetComponent<Collider>();
                Label(sq.transform, i == BingoRules.FreeIndex ? "FREE" : m_Card[i].ToString(), new Color(0.12f, 0.12f, 0.2f));

                var chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                chip.name = "Chip";
                Destroy(chip.GetComponent<Collider>());
                chip.transform.SetParent(sq.transform, false);
                chip.transform.localPosition = new Vector3(0, 0.6f, 0);
                chip.transform.localScale = new Vector3(0.75f, 0.25f, 0.75f);
                chip.GetComponent<Renderer>().sharedMaterial = chipMaterial;
                chip.SetActive(i == BingoRules.FreeIndex); // free square starts marked
                m_Chips[i] = chip;
            }
        }

        /// <summary>Marks or unmarks the square under the ray. Returns true if it hit a square.</summary>
        public bool TryToggle(Ray ray)
        {
            if (m_Card == null || !Physics.Raycast(ray, out var hit, 10f)) return false;
            int i = System.Array.IndexOf(m_Squares, hit.collider);
            if (i < 0 || i == BingoRules.FreeIndex) return i >= 0;
            m_Chips[i].SetActive(!m_Chips[i].activeSelf);
            return true;
        }

        /// <summary>Squares marked but not yet called (shown when a claim is rejected).</summary>
        public List<int> WrongMarks(ICollection<int> called)
        {
            var wrong = new List<int>();
            if (m_Card == null) return wrong;
            for (int i = 0; i < BingoRules.CellCount; i++)
                if (IsMarked(i) && !BingoRules.IsCovered(m_Card, i, called)) wrong.Add(m_Card[i]);
            return wrong;
        }

        static GameObject Block(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static void Label(Transform square, string text, Color color)
        {
            var go = new GameObject("Label");
            // Parent to the square's parent so the label isn't stretched by the square's scale.
            go.transform.SetParent(square.parent, false);
            go.transform.localPosition = square.localPosition + new Vector3(0, square.localScale.y / 2f + 0.0005f, 0);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // lie flat, readable from the near edge
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontStyle = FontStyles.Bold;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.01f;
            tmp.fontSizeMax = 0.3f;
            tmp.rectTransform.sizeDelta = new Vector2(square.localScale.x * 0.85f, square.localScale.z * 0.7f);
        }
    }
}
