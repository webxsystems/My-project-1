using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ARBingo
{
    public enum BingoPhase : byte { Lobby, Playing, Ended }

    /// <summary>
    /// Shared game state (prefab, spawned by the host via BingoSession). Only the host writes it: it calls numbers,
    /// deals cards and decides the winner. Everyone else reads it.
    /// </summary>
    public class BingoGame : NetworkBehaviour
    {
        public static BingoGame Instance { get; private set; }

        [Tooltip("Seconds between called numbers.")]
        [SerializeField] float callInterval = 5f;

        public readonly NetworkVariable<BingoPhase> Phase = new(BingoPhase.Lobby);
        public readonly NetworkVariable<int> WinnerPlayerNumber = new(0); // 0 = nobody yet
        public NetworkList<byte> Called;

        readonly List<int> m_Deck = new();
        float m_NextCallTime;

        public int LastCalled => Called != null && Called.Count > 0 ? Called[Called.Count - 1] : 0;

        void Awake()
        {
            Instance = this;
            Called = new NetworkList<byte>();
        }

        public override void OnDestroy()
        {
            if (Instance == this) Instance = null;
            base.OnDestroy();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                Phase.Value = BingoPhase.Lobby;
                WinnerPlayerNumber.Value = 0;
                Called.Clear();
            }
        }

        /// <summary>The called numbers as a set (works on host and clients).</summary>
        public HashSet<int> CalledSet()
        {
            var set = new HashSet<int>();
            foreach (var n in Called) set.Add(n);
            return set;
        }

        // ---------- Host only ----------

        /// <summary>Starts a fresh round: new cards for everyone, empty call list.</summary>
        public void StartRound()
        {
            if (!IsServer) return;
            Called.Clear();
            WinnerPlayerNumber.Value = 0;

            m_Deck.Clear();
            for (int n = 1; n <= BingoRules.MaxNumber; n++) m_Deck.Add(n);
            for (int i = m_Deck.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (m_Deck[i], m_Deck[j]) = (m_Deck[j], m_Deck[i]);
            }

            foreach (var player in BingoPlayer.All) player.DealNewCard();

            Phase.Value = BingoPhase.Playing;
            m_NextCallTime = Time.time + 1.5f;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || Phase.Value != BingoPhase.Playing) return;
            if (Time.time < m_NextCallTime) return;
            m_NextCallTime = Time.time + callInterval;
            CallNext();
        }

        /// <summary>Calls the next number. Public so tests can drive the game quickly.</summary>
        public void CallNext()
        {
            if (!IsServer || Phase.Value != BingoPhase.Playing) return;
            if (m_Deck.Count == 0)
            {
                Phase.Value = BingoPhase.Ended; // every ball called, nobody claimed
                return;
            }
            int n = m_Deck[m_Deck.Count - 1];
            m_Deck.RemoveAt(m_Deck.Count - 1);
            Called.Add((byte)n);
        }

        /// <summary>Host checks a claim against the player's card and the called numbers.</summary>
        public bool TryClaim(BingoPlayer player)
        {
            if (!IsServer || Phase.Value != BingoPhase.Playing) return false;
            var card = BingoRules.GenerateCard(player.CardSeed.Value);
            if (!BingoRules.HasBingo(card, CalledSet())) return false;
            WinnerPlayerNumber.Value = player.PlayerNumber.Value;
            Phase.Value = BingoPhase.Ended;
            return true;
        }
    }
}
