using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
namespace PickDoll
{
    public sealed class WeekSixHud : MonoBehaviour
    {
        public MachineController machine;
        public OrbitView orbit;
        public bool compactHeader;
        private ClawCycle cycle;
        private AutomaticRestock restock;
        private Font font;
        private RectTransform safe;
        private Rect previousSafe;
        private Vector2 previousSize;
        private Text count,status,grabText,zoomText,roundText;
        private Text scoreLabel, viewText;
        private RectTransform guide;
        private bool english;
        private float guideUntil, roundUntil;
        private float lastZoom = 1;
        private string Caption(string korean, string englishText) => english ? englishText : korean;
        private Button grab;
        private AnalogJoystick joystick;
        private OrbitDragArea drag;
        private readonly Color cream=new Color(1,.94f,.91f);
        private readonly Color plum=new Color(.22f,.10f,.20f);
        private void Awake() {
            english = Application.systemLanguage == SystemLanguage.English;
            restock=machine.GetComponent<AutomaticRestock>();Application.targetFrameRate=60;cycle=machine.GetComponent<ClawCycle>();font=KoreanUi.Typeface;
            var events=new GameObject("Input Events",typeof(EventSystem),typeof(InputSystemUIInputModule));events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            var canvas=new GameObject("PickDoll Touch HUD",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(900,1600);scaler.matchWidthOrHeight=.5f;
            safe=Rect("Safe Area",canvas.transform,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
            // The 3D camera only clears its viewport. Opaque UI backdrops clear changing
            // text outside that viewport instead of retaining pixels from earlier frames.
            var footer=Rect("Controls backdrop",safe,Vector2.zero,new Vector2(1,0),Vector2.zero,new Vector2(0,440));
            var footerImage=footer.gameObject.AddComponent<Image>();footerImage.color=new Color(.08f,.055f,.105f);footerImage.raycastTarget=false;
            if(!compactHeader){var header=Rect("Header backdrop",safe,new Vector2(0,1),Vector2.one,new Vector2(0,-205),Vector2.zero);var image=header.gameObject.AddComponent<Image>();image.color=footerImage.color;image.raycastTarget=false;}
            var cameraArea=Rect("Camera gestures",safe,Vector2.zero,Vector2.one,new Vector2(0,440),new Vector2(0,compactHeader?0:-205));
            cameraArea.gameObject.AddComponent<Image>().color=Color.clear;drag=cameraArea.gameObject.AddComponent<OrbitDragArea>();drag.orbit=orbit;
            if(compactHeader) {
                var title=Panel("Compact title",safe,new Vector2(0,1),new Vector2(123,-45),new Vector2(206,66),new Color(.20f,.08f,.18f,.85f),22,false);
                Label("PickDoll",title,new Vector2(.5f,.5f),Vector2.zero,new Vector2(190,58),32,cream);
                var score=Panel("Collection counter",safe,new Vector2(1,1),new Vector2(-108,-53),new Vector2(176,88),new Color(.20f,.08f,.18f,.9f),22,false);
                scoreLabel = Label("",score,new Vector2(.5f,.5f),new Vector2(0,25),new Vector2(160,44),24,cream);
                count=Label("0",score,new Vector2(.5f,.5f),new Vector2(0,-17),new Vector2(160,78),45,Color.white);
                viewText = Button("VIEW",safe,new Vector2(.5f,1),new Vector2(0,-45),new Vector2(158,68),ChangeView,new Color(.30f,.14f,.26f,.95f),28).GetComponentInChildren<Text>();
                zoomText=CameraGuide(new Vector2(.5f,0),new Vector2(0,460));
            }else {
            Label("PickDoll",safe,new Vector2(0,1),new Vector2(205,-65),new Vector2(330,74),48,cream,TextAnchor.MiddleLeft);

            var score=Panel("Collection counter",safe,new Vector2(1,1),new Vector2(-132,-130),new Vector2(190,100),new Color(.23f,.12f,.22f),24);
            scoreLabel = Label("",score,new Vector2(.5f,.5f),new Vector2(0,28),new Vector2(170,44),24,cream);
            count=Label("0",score,new Vector2(.5f,.5f),new Vector2(0,-13),new Vector2(170,92),56,Color.white);
            viewText = Button("VIEW",safe,new Vector2(1,1),new Vector2(-132,-43),new Vector2(190,64),ChangeView,new Color(.43f,.23f,.37f),28).GetComponentInChildren<Text>();
            zoomText=CameraGuide(new Vector2(.5f,1),new Vector2(0,-179));
            }
            var panel=Rect("Touch controls",safe,Vector2.zero,new Vector2(1,0),new Vector2(20,20),new Vector2(-20,420));
            var surface=panel.gameObject.AddComponent<SoftPanel>();surface.radius=36;surface.color=new Color(.98f,.89f,.88f);
            status=Label("",panel,new Vector2(.5f,1),new Vector2(0,-35),new Vector2(0,52),29,plum);
            status.rectTransform.anchorMin = new Vector2(0,1);
            status.rectTransform.anchorMax = Vector2.one;
            status.rectTransform.sizeDelta = new Vector2(-24,52);
            var baseRing=Panel("Drag joystick",panel,new Vector2(.25f,.5f),new Vector2(0,-4),new Vector2(254,254),new Color(.87f,.68f,.75f),127);
            Panel("Joystick well",baseRing,new Vector2(.5f,.5f),Vector2.zero,new Vector2(228,228),new Color(.94f,.79f,.82f),114,false);
            for (int i=0; i<4; i++)
            {
                float angle = i * 90;
                var direction = Quaternion.Euler(0,0,angle);
                var arrow = Rect("Joystick direction",baseRing,new Vector2(.5f,.5f),new Vector2(.5f,.5f),Vector2.zero,Vector2.zero);
                arrow.anchoredPosition = direction * new Vector3(0,99);
                arrow.localRotation = direction;
                for (int side=-1; side<=1; side+=2)
                {
                    var stroke = Panel("Arrow stroke",arrow,new Vector2(.5f,.5f),new Vector2(side*5,0),new Vector2(5,15),plum,2,false);
                    stroke.localRotation = Quaternion.Euler(0,0,side*45);
                }
            }
            var knob=Panel("Joystick knob",baseRing,new Vector2(.5f,.5f),Vector2.zero,new Vector2(86,86),new Color(.72f,.25f,.45f),43,false);
            Panel("Paw pad",knob,new Vector2(.5f,.5f),new Vector2(0,-10),new Vector2(33,27),cream,14,false);
            for(int i=0;i<3;i++)Panel("Paw toe",knob,new Vector2(.5f,.5f),new Vector2((i-1)*19,14+(i==1?5:0)),new Vector2(14,17),cream,8,false);
            joystick=baseRing.gameObject.AddComponent<AnalogJoystick>();joystick.machine=machine;joystick.knob=knob;
            grab=Button("GRAB!",panel,new Vector2(.75f,.5f),new Vector2(0,18),new Vector2(330,178),()=>cycle.Press(),new Color(.75f,.20f,.42f),44);
            grabText=grab.GetComponentInChildren<Text>();
            roundText = Button("NEW ROUND",panel,new Vector2(.75f,0),new Vector2(0,62),new Vector2(286,68),
                () => { joystick.CancelTouch(); machine.ResetPosition(); roundUntil = Time.unscaledTime + 2; },
                new Color(.43f,.24f,.36f),29).GetComponentInChildren<Text>();
            guideUntil = Time.unscaledTime + 4;
            RefreshText();
            ApplySafeArea();
        }
        private void Update() {
            if(previousSafe!=Screen.safeArea||previousSize!=new Vector2(Screen.width,Screen.height)){joystick.CancelTouch();drag.CancelTouches();machine.ReleaseControls();ApplySafeArea();}
            RefreshText();
        }

        private void ChangeView()
        {
            orbit.NextPreset();
            guideUntil = Time.unscaledTime + 3;
        }

        private void RefreshText()
        {
            count.text = cycle.receiver.Count.ToString();
            scoreLabel.text = Caption("수집","Collected");
            viewText.text = Caption("시점","View");
            roundText.text = Caption("새 판","New Round");
            grab.interactable = cycle.CanPress;
            grabText.text = cycle.Phase == ClawCycle.Stage.Carry ? Caption("놓기","Release") :
                cycle.Busy ? Caption("뽑는 중…","Working…") :
                cycle.CanPress ? Caption("집기!","Grab!") : Caption(KoreanUi.MoveToAim,"Aim first");
            grabText.fontSize = 44;
            if (cycle.receiver.Store != null && cycle.receiver.Store.Error != null)
                status.text = Caption("저장 오류 · 앱 데이터를 삭제하지 마세요","Save error: keep app data");
            else if (restock && restock.WaitingForDelivery)
                status.text = Caption("배출 마무리 중…","Finishing delivery…");
            else if (Time.unscaledTime < roundUntil)
                status.text = Caption("새 판 시작","New round started");
            else if (cycle.Phase == ClawCycle.Stage.Lowering && cycle.PassiveSuspension)
                status.text = Caption("하강 중에도 조준할 수 있어요","Keep aiming while lowering");
            else
                status.text = "";

            if (Mathf.Abs(orbit.Zoom - lastZoom) >= .05f)
            {
                lastZoom = orbit.Zoom;
                guideUntil = Time.unscaledTime + 2.5f;
            }
            bool showGuide = Time.unscaledTime < guideUntil;
            if (guide.gameObject.activeSelf != showGuide) guide.gameObject.SetActive(showGuide);
            if (showGuide)
                zoomText.text = orbit.Zoom > 1.01f ?
                    Caption($"{orbit.Zoom:0.0}배 · 시점 버튼으로 초기화",$"{orbit.Zoom:0.0}× · View to reset") :
                    Caption("밀어서 회전 · 두 손가락으로 확대","Drag to rotate · Pinch to zoom");
        }
        private Text CameraGuide(Vector2 anchor,Vector2 position)
        {
            var backing=Rect("Camera guide backing",safe,anchor,anchor,Vector2.zero,Vector2.zero);
            guide = backing;
            backing.sizeDelta=new Vector2(610,52);
            backing.anchoredPosition=position;
            var image=backing.gameObject.AddComponent<Image>();
            image.color=new Color(.12f,.07f,.16f,.92f);
            image.raycastTarget=false;
            return Label("",backing,new Vector2(.5f,.5f),Vector2.zero,new Vector2(590,46),27,cream);
        }
        private void ApplySafeArea(){previousSafe=Screen.safeArea;previousSize=new Vector2(Screen.width,Screen.height);safe.anchorMin=new Vector2(previousSafe.xMin/Screen.width,previousSafe.yMin/Screen.height);safe.anchorMax=new Vector2(previousSafe.xMax/Screen.width,previousSafe.yMax/Screen.height);}
        private RectTransform Rect(string name,Transform parent,Vector2 min,Vector2 max,Vector2 low,Vector2 high){var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=min;r.anchorMax=max;r.offsetMin=low;r.offsetMax=high;return r;}
        private RectTransform Panel(string name,Transform parent,Vector2 anchor,Vector2 pos,Vector2 size,Color color,float radius,bool touch=true){var r=Rect(name,parent,anchor,anchor,Vector2.zero,Vector2.zero);r.sizeDelta=size;r.anchoredPosition=pos;var g=r.gameObject.AddComponent<SoftPanel>();g.color=color;g.radius=radius;g.raycastTarget=touch;return r;}
        private Text Label(string value,Transform parent,Vector2 anchor,Vector2 pos,Vector2 size,int fontSize,Color color,TextAnchor align=TextAnchor.MiddleCenter){var r=Rect(value,parent,anchor,anchor,Vector2.zero,Vector2.zero);r.sizeDelta=size;r.anchoredPosition=pos;var t=r.gameObject.AddComponent<Text>();t.font=font;t.text=value;t.fontSize=fontSize;t.fontStyle=FontStyle.Bold;t.resizeTextForBestFit=true;t.resizeTextMinSize=Mathf.Max(18,fontSize-8);t.resizeTextMaxSize=fontSize;t.color=color;t.alignment=align;t.raycastTarget=false;return t;}
        private Button Button(string text,Transform parent,Vector2 anchor,Vector2 pos,Vector2 size,UnityEngine.Events.UnityAction action,Color color,int fontSize){var r=Panel(text,parent,anchor,pos,size,color,Mathf.Min(44,size.y*.5f));var b=r.gameObject.AddComponent<Button>();b.targetGraphic=r.GetComponent<SoftPanel>();b.onClick.AddListener(action);string caption=text switch {"VIEW"=>"시점","GRAB!"=>KoreanUi.Grab,"NEW ROUND"=>"새 판",_=>text};Label(caption,r,new Vector2(.5f,.5f),Vector2.zero,size-new Vector2(16,8),fontSize,cream);return b;}
    }
}
