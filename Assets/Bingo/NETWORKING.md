# AR Bingo – networking decision record

## Versions (quoted from project files)

- `ProjectSettings/ProjectVersion.txt:1` → `m_EditorVersion: 6000.6.9f1`
- `Packages/manifest.json:13` → `"com.unity.netcode.gameobjects": "2.14.0",`
- `Packages/manifest.json:15` → `"com.unity.services.multiplayer": "2.5.1",`
- `Packages/packages-lock.json` → `"com.unity.transport": { "version": "6.6.0", "depth": 1,`
- `ProjectSettings/ProjectSettings.asset:90` → `runInBackground: 1` (clones keep ticking unfocused)

## Requirements

- 75-ball bingo, online, friends on different networks, join with a code.
- Casual and trusted: no ranked play, no money. Nothing needs instant reaction on a laggy link:
  a number is called every few seconds and a BINGO claim may take a round trip.
- Each player plays on their **own** table in AR. Nothing about the AR scene (card position,
  detected planes) is shared.

Budgets: up to 8 players per game; ~10 networked objects (1 game object + 1 per player);
NGO default tick (30 Hz) but state changes about once every 5 s; well under 1 KB/s per client.

## Decision

| Choice | Value | Requirement that decided it |
|---|---|---|
| Stack | Netcode for GameObjects (NGO) | No prediction / rollback / lag compensation need; GameObject project |
| Topology | Client-hosted listen server | Trusted casual game, no server hosting budget |
| Session flow | Session API: `CreateSessionAsync(...WithRelayNetwork())`, `JoinSessionByCodeAsync(code)` | Join by code across home networks |
| Start-up owner | The session's default network handler (`GameObjectsNetcodeNetworkHandler`) | Never call `StartHost`/`StartClient` ourselves |
| Host leaves | Game ends for everyone, players return to the menu | No host migration requested |
| NGO scene management | Off (`NetworkConfig.EnableSceneManagement = false` on the scene's NetworkManager) | One-scene game. With it on, AR Foundation's runtime "Simulated Environment Scene" (no path, not in the build list) made client synchronization fail on the host (`Scene '' couldn't be loaded because it has not been added to the build settings`). |
| Shared game object | `Assets/Bingo/Prefabs/BingoGame.prefab`, registered in `Assets/DefaultNetworkPrefabs.asset`, spawned by the host in `BingoSession.SpawnGame` on `NetworkManager.OnServerStarted` | An in-scene placed `Bingo Game` was not matched on a Windows build client (`[GetNetworkObjectToSpawn][GlobalObjectIdHash:2092476054] Failed to create object locally. NetworkPrefab could not be found`), so clients never got the called numbers. Spawning it like the player prefab avoids in-scene matching. |

APIs confirmed in installed source:
- `Library/PackageCache/com.unity.services.multiplayer@*/Runtime/Multiplayer/MultiplayerService.cs:54`
  `public Task<IHostSession> CreateSessionAsync(SessionOptions sessionOptions);`
- same file `:186` `public Task<ISession> JoinSessionByCodeAsync(string sessionCode)`
- `.../Modules/Network/SessionOptionsExtensions.cs` `public static T WithRelayNetwork<T>(this T options, string region = null)`
- `.../Handlers/NetworkHandler/GameObjectsNetcodeNetworkHandler.cs:49` `var networkManager = NetworkManager.Singleton;`
  (needs an active `NetworkManager` with a `UnityTransport` in the scene)

## Replication

| State | Writer | Replicated as | Clients do |
|---|---|---|---|
| Game phase (Lobby / Playing / Ended) | Host | `BingoGame.Phase` `NetworkVariable<BingoPhase>` | Show the right buttons |
| Called numbers | Host (timer) | `BingoGame.Called` `NetworkList<byte>` | Show last ball + history |
| Winner | Host (validated claim) | `BingoGame.WinnerPlayerNumber` `NetworkVariable<int>` | Show result |
| Each player's card | Host | `BingoPlayer.CardSeed` `NetworkVariable<int>` | Rebuild the same 5×5 card from the seed (`BingoRules.GenerateCard`) |
| Player number / name | Host on spawn | `BingoPlayer.PlayerNumber` `NetworkVariable<int>` | Label |
| Daubs (marked squares) | Owner, local only | not replicated (presentation) | Tap squares on the AR card |
| BINGO claim | Owner → host | `BingoPlayer.ClaimBingoRpc` (`SendTo.Server`) | Host checks the card against `Called`; rejection goes back with `ClaimRejectedRpc` (`SendTo.Owner`) |
| AR card pose | Local only | not replicated | Each player places the card on their own surface |

Interpolation / prediction: none needed (discrete state).

## Lifecycle

- Identity: the host assigns `PlayerNumber` and `CardSeed` when the player object spawns
  (not join order on the client).
- Late join: a player who joins mid-game gets a card and plays on with the numbers already called.
- Client disconnect: its player object despawns; the game continues.
- Host disconnect: the session ends; every client goes back to the menu.
- New round: the host presses **New game**, which deals new seeds to every player and clears `Called`.

## Verification log

**2026-12-04, single process (main Editor, Play mode), after the last source change:**

```
hosted=True code=TWJTRK isHost=True transport=UnityTransport players=1 me=#1 seed=1912868304
card=[7,29,42,57,74,3,17,32,52,66,11,19,0,48,68,4,28,31,56,71,9,16,39,46,69]
earlyClaimAccepted=False callsToBingo=34 phase=Ended winner=1 called=34
```

- Relay session created by `CreateSessionAsync(...WithRelayNetwork())`, NGO started as host by the
  session's network handler, player object spawned with a host-assigned number and card seed.
- Card columns respect B 1–15 … O 61–75; the free centre is 0.
- An early claim was rejected; after 34 calls a claim through `ClaimBingoRpc` ended the round.
- Console: 0 errors (`console status` groundTruth `consoleErrors: 0`).

**Multiplayer Play Mode: not usable on this machine yet.** The scenario
`Assets/Bingo/Tests/BingoTest.asset` (main Editor + 1 clone) never got a clone into Play mode:
the clone was either never launched or closed by the main Editor (`CloneSystems.Listen` →
`EditorApplication.Quit`) about a second after loading, with no error logged. Cross-process
testing used a Windows development build instead (below).

**2026-12-04, cross-process: main Editor (host) + Windows development build (client), over Relay,
after the last source change.** The build signed in under a separate auth profile, because two
copies of a build on one PC share an anonymous player id (`SessionConflict` otherwise).

Two bugs found and fixed during this run:
1. Scene management on: client sync failed on AR's simulated environment scene → turned off.
2. In-scene `Bingo Game` not matched on the client (`Failed to create object locally`) → now a
   prefab spawned by the host.

Final run, state read on each process (host: `script eval`; build: `script eval --runtime BingoAR`):

```
joined:   host players=[#1(client0,seed=205639194,me) #2(client1,seed=1474765126)] phase=Lobby
          build players=[#1(client0,seed=205639194) #2(client1,seed=1474765126,me)] phase=Lobby
start+5:  host  phase=Playing calledCount=6 called=[2,24,6,29,56,70]   (new seeds 1967847967 / 842780383 on both)
          build phase=Playing calledCount=6 called=[2,24,6,29,56,70]
early claim from build: host stays phase=Playing; build shows
          "Not yet! You need a full row, column or diagonal of called numbers."
claim after build's card has a line (38 calls):
          host  phase=Ended winner=2 calledCount=38   build phase=Ended winner=2 calledCount=38 (lists identical)
host leaves: build inGame=False status="The game has ended." menu shown, card hidden
```

Also seen: the host's 5 s timer kept calling between steps (6 → 7 → 8) and both sides tracked it.

Not yet tested: joining mid-round with the fixed build, phones over real networks (no Android/iOS
build modules installed), more than two players, a client leaving mid-round, network
latency/packet loss.
