using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace ARBingo
{
    /// <summary>One per connected player (the NetworkManager's player prefab).</summary>
    public class BingoPlayer : NetworkBehaviour
    {
        static readonly List<BingoPlayer> s_All = new();
        public static IReadOnlyList<BingoPlayer> All => s_All;
        public static BingoPlayer Local { get; private set; }

        public readonly NetworkVariable<int> PlayerNumber = new(0);
        public readonly NetworkVariable<int> CardSeed = new(0);

        /// <summary>Raised on the owner when the host rejects a BINGO claim.</summary>
        public static event Action ClaimRejected;

        public string DisplayName => PlayerNumber.Value > 0 ? $"Player {PlayerNumber.Value}" : "Player";

        public override void OnNetworkSpawn()
        {
            s_All.Add(this);
            if (IsOwner) Local = this;

            if (IsServer)
            {
                int highest = 0;
                foreach (var p in s_All) if (p != this) highest = Mathf.Max(highest, p.PlayerNumber.Value);
                PlayerNumber.Value = highest + 1;
                DealNewCard();
            }
        }

        public override void OnNetworkDespawn()
        {
            s_All.Remove(this);
            if (Local == this) Local = null;
        }

        /// <summary>Host only: gives this player a new random card.</summary>
        public void DealNewCard()
        {
            if (!IsServer) return;
            int seed;
            do { seed = UnityEngine.Random.Range(1, int.MaxValue); } while (seed == CardSeed.Value);
            CardSeed.Value = seed;
        }

        /// <summary>Called by the local player's BINGO button.</summary>
        public void ClaimBingo() => ClaimBingoRpc();

        [Rpc(SendTo.Server)]
        void ClaimBingoRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != OwnerClientId) return; // only claim for yourself
            var game = BingoGame.Instance;
            if (game == null || !game.TryClaim(this)) ClaimRejectedRpc();
        }

        [Rpc(SendTo.Owner)]
        void ClaimRejectedRpc() => ClaimRejected?.Invoke();
    }
}
