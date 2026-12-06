using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace PickDoll
{
    [DefaultExecutionOrder(350)]
    public sealed class GameServicesPanel : MonoBehaviour
    {
        public GameServicesController services;
        public bool IsOpen => panel && panel.gameObject.activeSelf;
        RectTransform safe, panel, backdrop;
        Text status, total, actionLabel;
        Text[] rows;
        Button action;
        Button connectGuest, keepGuest;
        public string StatusText => status ? status.text : "";
        public bool CanPressSignIn => action && action.interactable;

        void Start()
        {
            if (WeekSeventeenCheckIsolation.ManualPlayRequested || WeekSeventeenCheckIsolation.SuppressSceneStartup) return;
            if (!services) services = GetComponent<GameServicesController>();
            safe = GameObject.Find("Safe Area").GetComponent<RectTransform>();
            backdrop = Box("Play Games backdrop", safe, Vector2.zero, Vector2.zero);
            backdrop.anchorMin = Vector2.zero; backdrop.anchorMax = Vector2.one;
            backdrop.offsetMin = backdrop.offsetMax = Vector2.zero;
            backdrop.GetComponent<SoftPanel>().color = new Color(0, 0, 0, .5f);
            AddButton(backdrop, "", () => SetOpen(false));
            panel = Box("Play Games panel", safe, Vector2.zero, new Vector2(620, 620));
            Label(panel, "PLAY GAMES", 198, 30);
            status = Label(panel, "Guest play is always available.", 135, 23, 74);
            total = Label(panel, "", 70, 23);
            rows = new Text[3];
            for (int i = 0; i < rows.Length; i++) rows[i] = Label(panel, "", 12 - i * 42, 22);
            var login = Box("Sign in to Play Games", panel, new Vector2(0, -132), new Vector2(360, 46));
            actionLabel = AddButton(login, "SIGN IN", () => services.MainAction()); action = login.GetComponent<Button>();
            var connect = Box("Connect guest collection", panel, new Vector2(0, -132), new Vector2(420, 46));
            AddButton(connect, "MERGE GUEST + ACCOUNT", () => services.ChooseAccount(true)); connectGuest = connect.GetComponent<Button>();
            var separate = Box("Keep guest collection separate", panel, new Vector2(0, -186), new Vector2(420, 46));
            AddButton(separate, "USE ACCOUNT · KEEP GUEST", () => services.ChooseAccount(false)); keepGuest = separate.GetComponent<Button>();
            Label(panel, "Guest entries remain on this device. Matching receipt IDs count once.", -235, 17, 40);
            var close = Box("Close Play Games", panel, new Vector2(0, -282), new Vector2(220, 40));
            AddButton(close, "CLOSE", () => SetOpen(false));
            SetOpen(false);
        }
        public void SetOpen(bool open)
        {
            if (!panel) return;
            if (open)
            {
                GetComponent<ClawCycle>().machine.ReleaseControls();
                FindAnyObjectByType<AnalogJoystick>().CancelTouch();
                FindAnyObjectByType<OrbitDragArea>().CancelTouches();
            }
            backdrop.gameObject.SetActive(open); panel.gameObject.SetActive(open);
            if (open) { backdrop.SetAsLastSibling(); panel.SetAsLastSibling(); Refresh(); }
        }
        void Update()
        {
            if (!panel) return;
            panel.sizeDelta = new Vector2(Mathf.Min(620, safe.rect.width - 32), 620);
            panel.localScale = Vector3.one * Mathf.Min(1, (safe.rect.height - 24) / 620);
            if (IsOpen) Refresh();
        }
        void Refresh()
        {
            var session = services.Session;
            if (session == null) return;
            if (services.NeedsAccountChoice)
            {
                status.text = "Connect guest progress to this account?\n" + services.SavedGamesMessage;
                total.text = "GUEST " + services.GetGuestTotal() + "  ·  ACCOUNT " + services.GetPendingAccountTotal() + "  ·  COMBINED " + services.GetPendingMergePreview();
                for (int i = 0; i < rows.Length; i++) rows[i].text = "";
                action.gameObject.SetActive(false); connectGuest.gameObject.SetActive(true); keepGuest.gameObject.SetActive(true);
                return;
            }
            switch (session.State)
            {
                case GameServicesState.SetupRequired: status.text = "Play Games is not available yet.\nYou can keep playing as a guest."; break;
                case GameServicesState.Unsupported: status.text = "Play Games is available on Android.\nYour local collection is still saved."; break;
                case GameServicesState.SigningIn: status.text = "Signing in...\nYou can close this and keep playing."; break;
                case GameServicesState.SignedIn: status.text = "Connected to Play Games."; break;
                case GameServicesState.Offline: status.text = "Offline. Your collection is saved locally."; break;
                case GameServicesState.Cancelled: status.text = "Guest mode. You can sign in later."; break;
                case GameServicesState.TimedOut: status.text = "Sign-in timed out. Keep playing or retry."; break;
                case GameServicesState.Failed: status.text = "Sign-in did not finish. Keep playing or retry."; break;
                default: status.text = "Sign in to send earned achievements."; break;
            }
            status.text = services.SavedGamesMessage + "\n" + status.text;
            if (!string.IsNullOrEmpty(services.CollectionBackupWarning))
                status.text += "\n" + services.CollectionBackupWarning;
            total.text = (services.IsAccountCollectionActive ? "ACCOUNT COLLECTION  " : "GUEST COLLECTION  ") + session.Total;
            for (int i = 0; i < rows.Length; i++)
            {
                int threshold = session.Milestones[i].Threshold;
                var state = session.MilestoneState(threshold);
                string label = state == MilestoneSyncState.Locked ? "Not reached" : state == MilestoneSyncState.Sent ? "Sent to Play Games" :
                    state == MilestoneSyncState.Sending ? "Sending..." : state == MilestoneSyncState.RetryRequired ? "Retry available" :
                    state == MilestoneSyncState.RetryWaiting ? "Waiting to retry" : "Ready to sync";
                rows[i].text = threshold + " COLLECTED   /   " + label;
            }
            bool pending = session.Milestones.Any(r => session.Total >= r.Threshold && session.MilestoneState(r.Threshold) != MilestoneSyncState.Sent);
            actionLabel.text = session.State == GameServicesState.SigningIn ? "SIGNING IN..." : services.SavedGamesNeedsReview
                ? (services.CanAcknowledgeSavedGamesReview ? "REVIEW CONFLICT & RETRY SAVE" : "CONFLICT NEEDS SUPPORT REVIEW") :
                session.IsAuthenticated ? (services.SavedGamesSyncPending ? "SYNCING…" :
                    services.CanManuallySync ? "SYNC AGAIN" : pending ? "RETRY ACHIEVEMENTS" : "CONNECTED") : "SIGN IN";
            action.gameObject.SetActive(true); connectGuest.gameObject.SetActive(false); keepGuest.gameObject.SetActive(false);
            action.interactable = session.State != GameServicesState.SigningIn &&
                (services.CanAcknowledgeSavedGamesReview || session.CanSignIn &&
                    (!session.IsAuthenticated || !services.SavedGamesSyncPending && (pending || services.CanManuallySync)));
        }
        static RectTransform Box(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform), typeof(SoftPanel)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            rect.GetComponent<SoftPanel>().color = new Color(.25f, .12f, .22f, .98f);
            rect.GetComponent<SoftPanel>().radius = 14; return rect;
        }
        static Text Label(Transform parent, string value, float y, int fontSize, float height = 40)
        {
            var rect = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = new Vector2(0, .5f); rect.anchorMax = new Vector2(1, .5f);
            rect.anchoredPosition = new Vector2(0, y); rect.sizeDelta = new Vector2(-40, height);
            var label = rect.GetComponent<Text>(); label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.text = value; label.fontSize = fontSize; label.color = new Color(1, .93f, .88f);
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 15; label.resizeTextMaxSize = fontSize;
            return label;
        }
        static Text AddButton(RectTransform rect, string text, UnityEngine.Events.UnityAction clicked)
        {
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = rect.GetComponent<SoftPanel>();
            button.onClick.AddListener(clicked);
            var label = Label(rect, text, 0, 22, rect.rect.height);
            label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(8, 0); label.rectTransform.offsetMax = new Vector2(-8, 0);
            return label;
        }
    }
}
