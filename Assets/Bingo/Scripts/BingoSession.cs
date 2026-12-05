using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace ARBingo
{
    /// <summary>
    /// Hosting and joining by code. The session starts and stops Netcode itself
    /// (Relay network), so nothing here calls StartHost / StartClient.
    /// </summary>
    public class BingoSession : MonoBehaviour
    {
        [SerializeField] int maxPlayers = 8;
        [Tooltip("The shared game-state prefab (BingoGame). The host spawns it when a game starts.")]
        [SerializeField] NetworkObject gamePrefab;

        public ISession Session { get; private set; }
        public bool Busy { get; private set; }
        public string Status { get; private set; } = "";
        public bool InGame => Session != null;

        /// <summary>Clears a leftover message (e.g. an old connection error) from the menu.</summary>
        public void ClearStatus()
        {
            if (!Busy) Status = "";
        }

        /// <summary>Raised when the game ends for us (we left, host left, or we were removed).</summary>
        public event Action Ended;

        void Start()
        {
            if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnServerStarted += SpawnGame;
        }

        void OnDestroy()
        {
            if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnServerStarted -= SpawnGame;
        }

        // Host only: the shared game object is spawned at runtime (not placed in the scene) so it
        // reaches clients the same way player objects do.
        void SpawnGame()
        {
            if (BingoGame.Instance == null && gamePrefab != null)
                Instantiate(gamePrefab).Spawn();
        }

        async Task SignInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        public async Task<bool> HostAsync()
        {
            return await Run("Creating game…", async () =>
            {
                await SignInAsync();
                var options = new SessionOptions { MaxPlayers = maxPlayers }.WithRelayNetwork();
                Attach(await MultiplayerService.Instance.CreateSessionAsync(options));
            });
        }

        public async Task<bool> JoinAsync(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { Status = "Type the game code first."; return false; }
            return await Run("Joining game…", async () =>
            {
                await SignInAsync();
                Attach(await MultiplayerService.Instance.JoinSessionByCodeAsync(code));
            });
        }

        public async Task LeaveAsync(string reason = "")
        {
            var s = Session;
            if (s == null) return;
            Detach();
            Status = reason;
            Ended?.Invoke();
            try { await s.LeaveAsync(); } catch (Exception e) { Debug.LogWarning($"[Bingo] Leave: {e.Message}"); }
        }

        async Task<bool> Run(string busyText, Func<Task> action)
        {
            if (Busy || InGame) return false;
            Busy = true;
            Status = busyText;
            try
            {
                await action();
                Status = "";
                return true;
            }
            catch (Exception e)
            {
                Status = e is SessionException se ? $"Couldn't connect ({se.Error})." : "Couldn't connect. Check the code and your internet.";
                Debug.LogWarning($"[Bingo] {e}");
                return false;
            }
            finally { Busy = false; }
        }

        void Attach(ISession session)
        {
            Session = session;
            session.RemovedFromSession += OnLost;
            session.Deleted += OnLost;
            if (NetworkManager.Singleton != null)
                NetworkManager.Singleton.OnClientStopped += OnNetworkStopped;
        }

        void Detach()
        {
            if (Session != null)
            {
                Session.RemovedFromSession -= OnLost;
                Session.Deleted -= OnLost;
            }
            if (NetworkManager.Singleton != null)
                NetworkManager.Singleton.OnClientStopped -= OnNetworkStopped;
            Session = null;
        }

        void OnNetworkStopped(bool wasHost) => OnLost();

        void OnLost()
        {
            if (Session == null) return;
            _ = LeaveAsync("The game has ended.");
        }

        async void OnApplicationQuit() => await LeaveAsync();
    }
}
