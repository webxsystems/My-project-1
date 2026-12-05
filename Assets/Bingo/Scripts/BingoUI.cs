using System.Text;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ARBingo
{
    /// <summary>
    /// Screen-space UI, built in code: the host/join menu and the in-game HUD.
    /// It only reads shared state and forwards button presses.
    /// </summary>
    public class BingoUI : MonoBehaviour
    {
        [SerializeField] BingoSession session;
        [SerializeField] BingoARPlacer placer;
        [SerializeField] BingoCardView card;

        static readonly Color Ink = new(0.12f, 0.12f, 0.2f);
        static readonly Color Gold = new(1f, 0.77f, 0.25f);
        static readonly Color Panel = new(1f, 1f, 1f, 0.92f);
        static readonly Color Accent = new(0.85f, 0.2f, 0.35f);

        GameObject m_Menu, m_Hud;
        TMP_InputField m_CodeField;
        TextMeshProUGUI m_MenuStatus, m_Code, m_Ball, m_History, m_Info, m_Toast;
        Button m_HostButton, m_JoinButton, m_ClearButton, m_StartButton, m_BingoButton, m_PlaceButton, m_MoveButton;
        TextMeshProUGUI m_StartLabel;
        float m_ToastUntil;

        void Start()
        {
            Build();
            BingoPlayer.ClaimRejected += OnClaimRejected;
            session.Ended += () => placer.Unplace();
        }

        void OnDestroy() => BingoPlayer.ClaimRejected -= OnClaimRejected;

        void OnClaimRejected()
        {
            var game = BingoGame.Instance;
            var wrong = game != null ? card.WrongMarks(game.CalledSet()) : null;
            Toast(wrong != null && wrong.Count > 0
                ? $"Not yet! {string.Join(", ", wrong)} {(wrong.Count == 1 ? "hasn't" : "haven't")} been called."
                : "Not yet! You need a full row, column or diagonal of called numbers.");
        }

        void Toast(string text)
        {
            m_Toast.text = text;
            m_Toast.transform.parent.gameObject.SetActive(true);
            m_ToastUntil = Time.time + 3.5f;
        }

        void Update()
        {
            bool inGame = session.InGame && BingoPlayer.Local != null;
            m_Menu.SetActive(!inGame);
            m_Hud.SetActive(inGame);
            if (m_Toast.transform.parent.gameObject.activeSelf && Time.time > m_ToastUntil)
                m_Toast.transform.parent.gameObject.SetActive(false);

            if (!inGame)
            {
                m_MenuStatus.text = session.Status;
                m_HostButton.interactable = m_JoinButton.interactable = m_ClearButton.interactable = !session.Busy;
                return;
            }

            var game = BingoGame.Instance;
            var me = BingoPlayer.Local;
            bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost;
            var phase = game != null ? game.Phase.Value : BingoPhase.Lobby;

            m_Code.text = $"Game code  <b>{session.Session?.Code}</b>   ·   {me.DisplayName}   ·   {BingoPlayer.All.Count} playing";

            int last = game != null ? game.LastCalled : 0;
            m_Ball.text = phase switch
            {
                BingoPhase.Playing when last > 0 => BingoRules.Label(last),
                BingoPhase.Playing => "…",
                _ => ""
            };
            m_Ball.transform.parent.gameObject.SetActive(phase == BingoPhase.Playing);

            if (game != null && game.Called.Count > 1)
            {
                var sb = new StringBuilder("Before: ");
                for (int i = game.Called.Count - 2, shown = 0; i >= 0 && shown < 6; i--, shown++)
                    sb.Append(BingoRules.Label(game.Called[i])).Append("   ");
                m_History.text = sb.ToString();
            }
            else m_History.text = "";

            if (placer.TrackingLost)
                m_Info.text = "Lost track of the room.\nPoint at the table and move your phone slowly.";
            else if (!placer.Placed)
                m_Info.text = (placer.LostCard ? "Tracking dropped, so your card was picked up (marks kept).\n" : "") +
                              (placer.PlanesFound ? "Tap a table or floor to put your card down." : "Move your phone slowly to find a flat surface…");
            else if (phase == BingoPhase.Lobby)
                m_Info.text = isHost ? "Press Start when everyone has joined." : "Waiting for the host to start…";
            else if (phase == BingoPhase.Playing)
                m_Info.text = "Tap a square on your card to mark it.";
            else
            {
                int w = game.WinnerPlayerNumber.Value;
                m_Info.text = w == 0 ? "All 75 balls called. No winner this time!"
                    : w == me.PlayerNumber.Value ? "<color=#C8961E><b>BINGO! You win!</b></color>"
                    : $"Player {w} got BINGO!";
                if (isHost) m_Info.text += "\nPress New game to play again.";
            }

            m_PlaceButton.gameObject.SetActive(!placer.Placed);
            m_MoveButton.gameObject.SetActive(placer.Placed);
            m_StartButton.gameObject.SetActive(isHost && phase != BingoPhase.Playing);
            m_StartLabel.text = phase == BingoPhase.Lobby ? "Start" : "New game";
            m_BingoButton.gameObject.SetActive(phase == BingoPhase.Playing);
        }

        // ---------------- building ----------------

        void Build()
        {
            var canvasGo = new GameObject("Bingo UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            var root = (RectTransform)canvasGo.transform;

            // ----- Menu -----
            m_Menu = Box("Menu", root, new Vector2(0.08f, 0.3f), new Vector2(0.92f, 0.7f), Panel).gameObject;
            var menu = (RectTransform)m_Menu.transform;
            Text("Title", menu, new Vector2(0, 0.78f), new Vector2(1, 0.97f), "TRUMP BINGO", 88, Accent, FontStyles.Bold);
            m_HostButton = Button("Host", menu, new Vector2(0.1f, 0.58f), new Vector2(0.9f, 0.73f), "Host a game", Accent, Color.white, OnHost, out _);
            Text("Or", menu, new Vector2(0, 0.48f), new Vector2(1, 0.57f), "or join a friend's game", 40, Ink, FontStyles.Normal);
            m_CodeField = Input("Code", menu, new Vector2(0.1f, 0.32f), new Vector2(0.68f, 0.46f), "Game code");
            m_ClearButton = Button("Clear", menu, new Vector2(0.7f, 0.32f), new Vector2(0.9f, 0.46f), "Clear", new Color(0.55f, 0.55f, 0.6f), Color.white, OnClear, out var clearLabel);
            clearLabel.fontSize = 40;
            m_JoinButton = Button("Join", menu, new Vector2(0.1f, 0.15f), new Vector2(0.9f, 0.3f), "Join", Ink, Color.white, OnJoin, out _);
            m_MenuStatus = Text("Status", menu, new Vector2(0.05f, 0.01f), new Vector2(0.95f, 0.13f), "", 36, Accent, FontStyles.Normal);

            // ----- HUD -----
            m_Hud = new GameObject("HUD", typeof(RectTransform));
            var hud = (RectTransform)m_Hud.transform;
            hud.SetParent(root, false);
            Stretch(hud, Vector2.zero, Vector2.one);

            var top = Box("Top bar", hud, new Vector2(0, 0.93f), new Vector2(1, 1), Panel);
            m_Code = Text("Code", top, new Vector2(0.03f, 0), new Vector2(0.78f, 1), "", 34, Ink, FontStyles.Normal);
            m_Code.alignment = TextAlignmentOptions.MidlineLeft;
            Button("Leave", top, new Vector2(0.8f, 0.15f), new Vector2(0.98f, 0.85f), "Leave", Ink, Color.white, OnLeave, out _);

            var ball = Box("Ball", hud, new Vector2(0.3f, 0.79f), new Vector2(0.7f, 0.92f), Gold);
            m_Ball = Text("Number", ball, Vector2.zero, Vector2.one, "", 110, Ink, FontStyles.Bold);
            m_History = Text("History", hud, new Vector2(0.03f, 0.745f), new Vector2(0.97f, 0.79f), "", 34, Color.white, FontStyles.Bold);
            m_History.outlineWidth = 0.2f; m_History.outlineColor = Color.black;

            var info = Box("Info", hud, new Vector2(0.05f, 0.17f), new Vector2(0.95f, 0.26f), Panel);
            m_Info = Text("Text", info, new Vector2(0.03f, 0), new Vector2(0.97f, 1), "", 38, Ink, FontStyles.Normal);

            m_PlaceButton = Button("Place here", hud, new Vector2(0.25f, 0.27f), new Vector2(0.75f, 0.33f), "Place card in front of me", Ink, Color.white, placer.PlaceInFront, out _);
            m_MoveButton = Button("Move card", hud, new Vector2(0.3f, 0.27f), new Vector2(0.7f, 0.33f), "Move card", Ink, Color.white, placer.Unplace, out _);
            m_StartButton = Button("Start", hud, new Vector2(0.05f, 0.04f), new Vector2(0.4f, 0.14f), "Start", Ink, Color.white, OnStart, out m_StartLabel);
            m_BingoButton = Button("BINGO", hud, new Vector2(0.45f, 0.03f), new Vector2(0.95f, 0.15f), "BINGO!", Accent, Color.white, OnBingo, out var bingoLabel);
            bingoLabel.fontSize = 80;

            var toast = Box("Toast", hud, new Vector2(0.08f, 0.45f), new Vector2(0.92f, 0.55f), new Color(0.1f, 0.1f, 0.15f, 0.9f));
            m_Toast = Text("Text", toast, new Vector2(0.04f, 0), new Vector2(0.96f, 1), "", 40, Color.white, FontStyles.Bold);
            toast.gameObject.SetActive(false);
        }

        async void OnHost() => await session.HostAsync();
        async void OnJoin() => await session.JoinAsync(m_CodeField.text);
        async void OnLeave() => await session.LeaveAsync();

        void OnClear()
        {
            m_CodeField.text = "";
            m_CodeField.DeactivateInputField();
            session.ClearStatus();
        }
        void OnStart() => BingoGame.Instance?.StartRound();
        void OnBingo() => BingoPlayer.Local?.ClaimBingo();

        static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static RectTransform Box(string name, RectTransform parent, Vector2 min, Vector2 max, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Stretch(rt, min, max);
            go.GetComponent<Image>().color = color;
            return rt;
        }

        static TextMeshProUGUI Text(string name, RectTransform parent, Vector2 min, Vector2 max, string text, float size, Color color, FontStyles style)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            Stretch(rt, min, max);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.text = text; t.fontSize = size; t.color = color; t.fontStyle = style;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        static Button Button(string name, RectTransform parent, Vector2 min, Vector2 max, string label, Color bg, Color fg, UnityAction onClick, out TextMeshProUGUI text)
        {
            var rt = Box(name, parent, min, max, bg);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = rt.GetComponent<Image>();
            b.onClick.AddListener(onClick);
            text = Text("Label", rt, Vector2.zero, Vector2.one, label, 46, fg, FontStyles.Bold);
            return b;
        }

        static TMP_InputField Input(string name, RectTransform parent, Vector2 min, Vector2 max, string placeholder)
        {
            var rt = Box(name, parent, min, max, new Color(0.93f, 0.93f, 0.96f));
            var area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D));
            var areaRt = (RectTransform)area.transform;
            areaRt.SetParent(rt, false);
            Stretch(areaRt, new Vector2(0.04f, 0), new Vector2(0.96f, 1));

            var ph = Text("Placeholder", areaRt, Vector2.zero, Vector2.one, placeholder, 50, new Color(0.5f, 0.5f, 0.55f), FontStyles.Italic);
            var tx = Text("Text", areaRt, Vector2.zero, Vector2.one, "", 56, Ink, FontStyles.Bold);

            var field = rt.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = areaRt;
            field.textComponent = tx;
            field.placeholder = ph;
            field.characterLimit = 12;
            field.onValidateInput = (s, i, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            return field;
        }
    }
}
