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
            Label(panel, "Play 게임즈", 235, 30);
            status = Label(panel, "게스트로 계속 플레이할 수 있어요.", 148, 23, 112);
            total = Label(panel, "", 70, 23);
            rows = new Text[3];
            for (int i = 0; i < rows.Length; i++) rows[i] = Label(panel, "", 12 - i * 42, 22);
            var login = Box("Sign in to Play Games", panel, new Vector2(0, -132), new Vector2(360, 46));
            actionLabel = AddButton(login, "로그인", () => services.MainAction()); action = login.GetComponent<Button>();
            var connect = Box("Connect guest collection", panel, new Vector2(0, -132), new Vector2(420, 46));
            AddButton(connect, "게스트 기록과 계정 합치기", () => services.ChooseAccount(true)); connectGuest = connect.GetComponent<Button>();
            var separate = Box("Keep guest collection separate", panel, new Vector2(0, -186), new Vector2(420, 46));
            AddButton(separate, "계정 사용 · 게스트 기록 유지", () => services.ChooseAccount(false)); keepGuest = separate.GetComponent<Button>();
            Label(panel, "게스트 기록은 이 기기에 남아요. 같은 획득 기록은 한 번만 집계돼요.", -235, 17, 40);
            var close = Box("Close Play Games", panel, new Vector2(0, -282), new Vector2(220, 40));
            AddButton(close, "닫기", () => SetOpen(false));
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
                status.text = "게스트 기록을 이 계정과 합칠까요?\n" + services.SavedGamesMessage;
                total.text = "게스트 " + services.GetGuestTotal() + "  ·  계정 " + services.GetPendingAccountTotal() + "  ·  합계 " + services.GetPendingMergePreview();
                for (int i = 0; i < rows.Length; i++) rows[i].text = "";
                action.gameObject.SetActive(false); connectGuest.gameObject.SetActive(true); keepGuest.gameObject.SetActive(true);
                return;
            }
            switch (session.State)
            {
                case GameServicesState.SetupRequired: status.text = "Play 게임즈를 아직 사용할 수 없어요.\n게스트로 계속 플레이할 수 있어요."; break;
                case GameServicesState.Unsupported: status.text = "Play 게임즈는 Android에서 사용할 수 있어요.\n인형 도감은 이 기기에 저장돼요."; break;
                case GameServicesState.SigningIn: status.text = "로그인 중…\n이 창을 닫고 계속 플레이할 수 있어요."; break;
                case GameServicesState.SignedIn: status.text = "Play 게임즈에 연결됐어요."; break;
                case GameServicesState.Offline: status.text = "오프라인 상태예요. 도감은 이 기기에 저장돼요."; break;
                case GameServicesState.Cancelled: status.text = "게스트 모드예요. 나중에 로그인할 수 있어요."; break;
                case GameServicesState.TimedOut: status.text = "로그인 시간이 초과됐어요. 계속 플레이하거나 다시 시도하세요."; break;
                case GameServicesState.Failed: status.text = "로그인이 완료되지 않았어요. 계속 플레이하거나 다시 시도하세요."; break;
                default: status.text = "로그인하면 획득한 업적을 동기화할 수 있어요."; break;
            }
            status.text = services.SavedGamesMessage + "\n" + status.text;
            if (!string.IsNullOrEmpty(services.CollectionBackupWarning))
                status.text += "\n저장 백업을 확인해야 해요.";
            total.text = (services.IsAccountCollectionActive ? "계정 수집  " : "게스트 수집  ") + session.Total;
            for (int i = 0; i < rows.Length; i++)
            {
                int threshold = session.Milestones[i].Threshold;
                var state = session.MilestoneState(threshold);
                string label = state == MilestoneSyncState.Locked ? "미달성" : state == MilestoneSyncState.Sent ? "동기화 완료" :
                    state == MilestoneSyncState.Sending ? "전송 중…" : state == MilestoneSyncState.RetryRequired ? "다시 시도 가능" :
                    state == MilestoneSyncState.RetryWaiting ? "다시 시도 대기 중" : "동기화 준비 완료";
                rows[i].text = threshold + "개 수집   /   " + label;
            }
            bool pending = session.Milestones.Any(r => session.Total >= r.Threshold && session.MilestoneState(r.Threshold) != MilestoneSyncState.Sent);
            actionLabel.text = session.State == GameServicesState.SigningIn ? "로그인 중…" : services.SavedGamesNeedsReview
                ? (services.CanAcknowledgeSavedGamesReview ? "충돌 확인 후 저장 재시도" : "충돌 검토가 필요해요") :
                session.IsAuthenticated ? (services.SavedGamesSyncPending ? "동기화 중…" :
                    services.CanManuallySync ? "다시 동기화" : pending ? "업적 다시 보내기" : "연결됨") : "로그인";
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
            var label = rect.GetComponent<Text>(); label.font = KoreanUi.Typeface;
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
