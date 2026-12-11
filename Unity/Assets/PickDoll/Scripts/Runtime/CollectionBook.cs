using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace PickDoll {
 [DefaultExecutionOrder(200)]
 public sealed class CollectionBook : MonoBehaviour {
  public Material silhouetteMaterial;public PrizeReceiver receiver;public Rigidbody[] models;public MachineController machine;public ComboTracker combo;
  public bool IsOpen=>modal&&modal.gameObject.activeSelf;
  public int SelectedIndex {get;private set;}
  private RectTransform modal,blocker;private Transform safe,stage,preview;private Camera previewCamera;private RenderTexture texture;
  private Text caption,comboText;private Font font;private Material silhouette;private float previousTimeScale=1;private bool machineWasEnabled;
  private Card[] cards;
  private ScrollRect list;
  private GridLayoutGroup grid;
  private Vector2 listSize;
  private bool thumbnailRenderingFailed;
  private int thumbnailCursor;
  private RectTransform achievements;
  private Text achievementSource;
  private ScrollRect achievementList;
  private HashSet<string> catalogSpecies;
  private CollectionStore speciesStore;
  private string speciesOwner;
  private int speciesTotal, collectedSpecies;
  private Text[] achievementProgress;
  private RawImage[] achievementIcons;
  private int displayedTotal=-1;
  private bool displayedGuest, achievementsInEnglish;
  private int displayedSpecies;
  private static readonly IReadOnlyList<AchievementCatalog.Rule> achievementRules=new AchievementCatalog("","","").Rules;
  internal int CollectedSpecies {
   get {
    var store=receiver.Store;
    if(store==null)return 0;
    if(store!=speciesStore||store.ActiveOwner!=speciesOwner||store.Total!=speciesTotal){
     speciesStore=store;
     speciesOwner=store.ActiveOwner;
     speciesTotal=store.Total;
     collectedSpecies=store.CountDistinctSpecies(catalogSpecies);
    }
    return collectedSpecies;
   }
  }
  private sealed class Card {
   public SoftPanel border;
   public RawImage icon;
   public Text name, quantity;
   public int count=-1;
   public RenderTexture thumbnail;
   public bool thumbnailUnlocked;
  }
  private const float CardHeight=164, CardGap=10, MinimumCardWidth=184;
  private static readonly Color LabelColor=new Color(1,.93f,.88f);
  private static readonly Color UndiscoveredColor=new Color32(176,176,176,255);
  private void Awake(){
   font=KoreanUi.Typeface;safe=GameObject.Find("Safe Area").transform;
   var open=Panel("Collection button",safe,new Vector2(.5f,1),new Vector2(0,-129),new Vector2(180,60),new Color(.32f,.14f,.26f));Button(open,"",()=>SetOpen(!IsOpen),26);
   HudShortcutIcon.Add(open,false,"도감","Collection");
   var meter=Panel("Combo meter",safe,new Vector2(.5f,0),new Vector2(0,510),new Vector2(290,42),new Color(.16f,.08f,.19f,.8f));meter.GetComponent<SoftPanel>().raycastTarget=false;comboText=Label(meter,"",20);
   blocker=Panel("Collection blocker",safe,new Vector2(.5f,.5f),Vector2.zero,Vector2.zero,new Color(.03f,.02f,.04f,.5f));blocker.anchorMin=Vector2.zero;blocker.anchorMax=Vector2.one;blocker.offsetMin=blocker.offsetMax=Vector2.zero;
   modal=Panel("Collection modal",safe,new Vector2(.5f,.5f),Vector2.zero,Vector2.zero,new Color(.12f,.07f,.16f,.98f));modal.anchorMin=new Vector2(.035f,.06f);modal.anchorMax=new Vector2(.965f,.94f);modal.offsetMin=modal.offsetMax=Vector2.zero;
   var close=Panel("Close collection",modal,new Vector2(1,1),new Vector2(-74,-40),new Vector2(125,48),new Color(.63f,.23f,.41f));Button(close,"닫기",()=>SetOpen(false),20);
   var heading=Panel("Book heading",modal,Vector2.zero,Vector2.zero,Vector2.zero,Color.clear);
   Place(heading,Vector2.up,Vector2.one,new Vector2(143,-67),new Vector2(-143,-17));
   heading.GetComponent<SoftPanel>().raycastTarget=false;
   Label(heading,"내 인형 도감",25);
   var view=Panel("Model preview",modal,new Vector2(.5f,.5f),Vector2.zero,Vector2.zero,Color.clear);view.anchorMin=new Vector2(.08f,.52f);view.anchorMax=new Vector2(.92f,.89f);view.offsetMin=view.offsetMax=Vector2.zero;
   view.GetComponent<SoftPanel>().raycastTarget=false;var imageRect=new GameObject("Preview image",typeof(RectTransform),typeof(RawImage)).GetComponent<RectTransform>();imageRect.SetParent(view,false);imageRect.anchorMin=Vector2.zero;imageRect.anchorMax=Vector2.one;imageRect.offsetMin=imageRect.offsetMax=Vector2.zero;var image=imageRect.GetComponent<RawImage>();image.color=Color.white;var fit=imageRect.gameObject.AddComponent<AspectRatioFitter>();fit.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fit.aspectRatio=1;var drag=imageRect.gameObject.AddComponent<BookModelDrag>();drag.book=this;
   CreatePreviewRig();image.texture=texture;
   silhouette=new Material(silhouetteMaterial);silhouette.color=new Color(.035f,.022f,.045f);
   var title=Panel("Selected plush name",modal,new Vector2(.5f,.49f),Vector2.zero,Vector2.zero,Color.clear);
   Place(title,new Vector2(.05f,.49f),new Vector2(.95f,.49f),new Vector2(0,-21),new Vector2(0,21));
   title.GetComponent<SoftPanel>().raycastTarget=false;
   caption=Label(title,"",25);
   catalogSpecies=new HashSet<string>(models.Select(body=>body.GetComponent<PrizeIdentity>().SpeciesId),System.StringComparer.Ordinal);
   CreateCardList();
   CreateAchievements();
   modal.gameObject.SetActive(false);blocker.gameObject.SetActive(false);previewCamera.gameObject.SetActive(false);
  }
  private void CreateAchievements(){
   achievementsInEnglish=Application.systemLanguage==SystemLanguage.English;
   var open=Panel("Open collection achievements",modal,Vector2.up,new Vector2(74,-40),new Vector2(125,48),new Color(.32f,.14f,.26f));
   Button(open,achievementsInEnglish?"Badges":"업적",()=>SetAchievements(true),20);
   achievements=Panel("Collection achievements",modal,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.12f,.07f,.16f));
   Place(achievements,Vector2.zero,Vector2.one,Vector2.zero,Vector2.zero);
   var back=Panel("Back to collection",achievements,Vector2.up,new Vector2(74,-40),new Vector2(125,48),new Color(.32f,.14f,.26f));
   Button(back,achievementsInEnglish?"Collection":"도감",()=>SetAchievements(false),20);
   var close=Panel("Close achievements",achievements,Vector2.one,new Vector2(-74,-40),new Vector2(125,48),new Color(.63f,.23f,.41f));
   Button(close,achievementsInEnglish?"Close":"닫기",()=>SetOpen(false),20);
   var heading=Panel("Achievement heading",achievements,Vector2.up,Vector2.zero,Vector2.zero,Color.clear);
   Place(heading,Vector2.up,Vector2.one,new Vector2(143,-67),new Vector2(-143,-17));
   Label(heading,achievementsInEnglish?"Achievements":"수집 업적",25);
   var source=Panel("Achievement progress source",achievements,Vector2.zero,Vector2.zero,Vector2.zero,Color.clear);
   Place(source,Vector2.up,Vector2.one,new Vector2(14,-126),new Vector2(-14,-73));
   source.GetComponent<SoftPanel>().raycastTarget=false;
   achievementSource=Label(source,"",22);
   var area=Panel("Achievement list",achievements,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.09f,.05f,.12f));
   Place(area,Vector2.zero,Vector2.one,new Vector2(14,14),new Vector2(-14,-132));
   achievementList=CreateScrollList(area,"Achievement");
   var content=new GameObject("Achievement rows",typeof(RectTransform)).GetComponent<RectTransform>();
   content.SetParent(achievementList.viewport,false);
   content.pivot=Vector2.up;
   Place(content,Vector2.up,Vector2.one,Vector2.zero,Vector2.zero);
   achievementList.content=content;
   const float rowHeight=112, gap=8;
   content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,gap+(rowHeight+gap)*achievementRules.Count);
   achievementProgress=new Text[achievementRules.Count];
   achievementIcons=new RawImage[achievementRules.Count];
   for(int i=0;i<achievementRules.Count;i++){
    var rule=achievementRules[i];
    float top=gap+(rowHeight+gap)*i;
    var badge=Panel("Collection "+rule.Badge,content,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.26f,.14f,.27f));
    Place(badge,Vector2.up,Vector2.one,new Vector2(4,-top-rowHeight),new Vector2(-4,-top));
    var iconRect=new GameObject("Achievement badge",typeof(RectTransform),typeof(RawImage)).GetComponent<RectTransform>();
    var icon=iconRect.GetComponent<RawImage>();icon.raycastTarget=false;
    var fitter=iconRect.gameObject.AddComponent<AspectRatioFitter>();
    fitter.aspectMode=AspectRatioFitter.AspectMode.FitInParent;fitter.aspectRatio=1;
    var iconBox=new GameObject("Badge area",typeof(RectTransform)).GetComponent<RectTransform>();
    iconBox.SetParent(badge,false);
    Place(iconBox,new Vector2(.05f,.13f),new Vector2(.27f,.87f),Vector2.zero,Vector2.zero);
    iconRect.SetParent(iconBox,false);
    achievementIcons[i]=icon;
    var title=Label(badge,rule.DisplayTitle(achievementsInEnglish),25);
    Place(title.rectTransform,new Vector2(.29f,.63f),new Vector2(.98f,.96f),Vector2.zero,Vector2.zero);
    var description=Label(badge,rule.Description(achievementsInEnglish),18);
    Place(description.rectTransform,new Vector2(.29f,.32f),new Vector2(.98f,.65f),Vector2.zero,Vector2.zero);
    var progress=Label(badge,"",22);
    Place(progress.rectTransform,new Vector2(.29f,.04f),new Vector2(.98f,.34f),Vector2.zero,Vector2.zero);
    achievementProgress[i]=progress;
   }
   achievements.gameObject.SetActive(false);
  }
  private void SetAchievements(bool value){
   achievements.gameObject.SetActive(value);
   previewCamera.gameObject.SetActive(IsOpen&&!value);
   achievementList.StopMovement();
   if(!value)return;
   list.StopMovement();
   achievements.SetAsLastSibling();
   for(int i=0;i<achievementIcons.Length;i++)
    if(!achievementIcons[i].texture)achievementIcons[i].texture=Resources.Load<Texture2D>("CollectionBadges/"+achievementRules[i].Badge);
   RefreshAchievements();
  }
  private void RefreshAchievements(){
   var store=receiver.Store;
   int total=store?.Total??0;
   int species=CollectedSpecies;
   bool guest=store==null||store.IsGuestActive;
   if(total==displayedTotal&&species==displayedSpecies&&guest==displayedGuest)return;
   displayedTotal=total;
   displayedGuest=guest;
   displayedSpecies=species;
   achievementSource.text=achievementsInEnglish
    ? (guest?"Guest collection":"Account collection")+$" · {total} collected · {species} species\nSeparate from Play Games sync"
    : (guest?"게스트 도감":"계정 도감")+" · "+total+"개 · "+species+"종\nPlay 게임즈 전송과 별개";
   for(int i=0;i<achievementRules.Count;i++){
    var rule=achievementRules[i];
    int goal=rule.Threshold;
    int progress=rule.Progress(total,species);
    bool earned=progress>=goal;
    achievementIcons[i].color=earned?Color.white:new Color(.66f,.66f,.70f);
    achievementProgress[i].color=earned?LabelColor:UndiscoveredColor;
    string progressLabel=Mathf.Min(progress,goal)+" / "+goal;
    achievementProgress[i].text=achievementsInEnglish
     ? progressLabel+(earned?" · Earned":" · In progress")
     : progressLabel+(rule.DistinctSpecies?"종":"개")+(earned?" · 달성":" · 진행 중");
   }
  }
  private static void Place(RectTransform rect,Vector2 min,Vector2 max,Vector2 insetMin,Vector2 insetMax){
   rect.anchorMin=min;rect.anchorMax=max;rect.offsetMin=insetMin;rect.offsetMax=insetMax;
  }
  private ScrollRect CreateScrollList(RectTransform area,string prefix){
   var scroll=area.gameObject.AddComponent<ScrollRect>();
   scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=42;
   var viewport=new GameObject(prefix=="Collection"?"Card viewport":"Achievement viewport",typeof(RectTransform),typeof(RectMask2D),typeof(Image)).GetComponent<RectTransform>();
   viewport.SetParent(area,false);
   Place(viewport,Vector2.zero,Vector2.one,new Vector2(8,8),new Vector2(-56,-8));
   viewport.GetComponent<Image>().color=Color.clear;
   scroll.viewport=viewport;
   var track=Panel(prefix+" scrollbar",area,Vector2.zero,Vector2.zero,Vector2.zero,Color.clear);
   Place(track,new Vector2(1,0),Vector2.one,new Vector2(-50,8),new Vector2(-6,-8));
   var bar=track.gameObject.AddComponent<Scrollbar>();
   var rail=Panel("Scrollbar rail",track,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.20f,.12f,.24f));
   Place(rail,Vector2.zero,Vector2.one,new Vector2(16,0),Vector2.zero);
   rail.GetComponent<SoftPanel>().raycastTarget=false;
   var slide=new GameObject("Scrollbar sliding area",typeof(RectTransform)).GetComponent<RectTransform>();
   slide.SetParent(rail,false);
   Place(slide,Vector2.zero,Vector2.one,new Vector2(4,4),new Vector2(-4,-4));
   var handle=Panel("Scrollbar handle",slide,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.78f,.53f,.70f));
   bar.handleRect=handle;bar.targetGraphic=handle.GetComponent<SoftPanel>();
   bar.direction=Scrollbar.Direction.BottomToTop;
   bar.value=1;
   scroll.verticalScrollbar=bar;

   return scroll;
  }
  private void CreateCardList(){
   var area=Panel("Collection list",modal,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.09f,.05f,.12f));
   Place(area,new Vector2(.035f,.035f),new Vector2(.965f,.455f),Vector2.zero,Vector2.zero);
   list=CreateScrollList(area,"Collection");
   var viewport=list.viewport;
   var content=new GameObject("Cards",typeof(RectTransform),typeof(GridLayoutGroup)).GetComponent<RectTransform>();
   content.SetParent(viewport,false);
   content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);
   content.anchoredPosition=Vector2.zero;content.sizeDelta=Vector2.zero;
   grid=content.GetComponent<GridLayoutGroup>();
   grid.padding=new RectOffset(4,4,4,4);
   grid.spacing=new Vector2(CardGap,CardGap);grid.constraint=GridLayoutGroup.Constraint.FixedColumnCount;
   list.content=content;


   cards=new Card[models.Length];
   for(int i=0;i<cards.Length;i++){
    int index=i;
    var card=Panel("Species "+i,content,Vector2.zero,Vector2.zero,Vector2.zero,Color.clear);
    var border=card.GetComponent<SoftPanel>();
    var button=card.gameObject.AddComponent<Button>();
    button.onClick.AddListener(()=>Select(index));
    var face=Panel("Card face",card,Vector2.zero,Vector2.zero,Vector2.zero,new Color(.26f,.14f,.27f));
    Place(face,Vector2.zero,Vector2.one,new Vector2(4,4),new Vector2(-4,-4));
    var faceGraphic=face.GetComponent<SoftPanel>();faceGraphic.raycastTarget=false;
    button.targetGraphic=faceGraphic;
    var iconRect=new GameObject("Plush thumbnail",typeof(RectTransform),typeof(RawImage)).GetComponent<RectTransform>();
    iconRect.SetParent(face,false);iconRect.anchorMin=iconRect.anchorMax=new Vector2(.5f,1);
    iconRect.anchoredPosition=new Vector2(0,-51);iconRect.sizeDelta=new Vector2(88,88);
    var icon=iconRect.GetComponent<RawImage>();icon.raycastTarget=false;icon.enabled=false;
    var name=Label(face,"",22);
    Place(name.rectTransform,Vector2.zero,Vector2.right,new Vector2(8,32),new Vector2(-8,60));
    name.resizeTextMinSize=16;
    var quantity=Label(face,"",19);
    Place(quantity.rectTransform,Vector2.zero,Vector2.right,new Vector2(8,7),new Vector2(-8,32));
    cards[i]=new Card{border=border,icon=icon,name=name,quantity=quantity};
   }
  }
  private void LayoutCards(){
   Vector2 size=list.viewport.rect.size;
   if(size==listSize||size.x<=0||size.y<=0)return;
   float oldOverflow=list.content.rect.height-listSize.y;
   float position=listSize==Vector2.zero||oldOverflow<=0?1:1-list.content.anchoredPosition.y/oldOverflow;
   listSize=size;
   int columns=Mathf.Clamp(Mathf.FloorToInt((size.x-grid.padding.horizontal+CardGap)/(MinimumCardWidth+CardGap)),1,4);
   int rows=Mathf.CeilToInt((float)cards.Length/columns);
   grid.constraintCount=columns;
   grid.cellSize=new Vector2((size.x-grid.padding.horizontal-(columns-1)*CardGap)/columns,CardHeight);
   list.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,grid.padding.vertical+rows*CardHeight+Mathf.Max(0,rows-1)*CardGap);
   LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
   list.StopMovement();
   list.verticalNormalizedPosition=Mathf.Clamp01(position);
  }
  private Text Button(RectTransform target,string value,UnityEngine.Events.UnityAction action,int size){var b=target.gameObject.AddComponent<Button>();b.targetGraphic=target.GetComponent<SoftPanel>();b.onClick.AddListener(action);return Label(target,value,size);}
  private RectTransform Panel(string name,Transform parent,Vector2 anchor,Vector2 position,Vector2 size,Color color){var r=new GameObject(name,typeof(RectTransform),typeof(CanvasRenderer),typeof(SoftPanel)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=r.anchorMax=anchor;r.anchoredPosition=position;r.sizeDelta=size;r.GetComponent<SoftPanel>().color=color;r.GetComponent<SoftPanel>().radius=16;return r;}
  private Text Label(Transform parent,string value,int size){var r=new GameObject("Label",typeof(RectTransform),typeof(Text)).GetComponent<RectTransform>();r.SetParent(parent,false);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=new Vector2(8,0);r.offsetMax=new Vector2(-8,0);var t=r.GetComponent<Text>();t.font=font;t.fontSize=size;t.alignment=TextAnchor.MiddleCenter;t.color=LabelColor;t.text=value;t.raycastTarget=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=12;t.resizeTextMaxSize=size;return t;}
  public void SetOpen(bool value){
   if(IsOpen==value)return;
   machine.ReleaseControls();
   FindAnyObjectByType<AnalogJoystick>().CancelTouch();
   FindAnyObjectByType<OrbitDragArea>().CancelTouches();
   if(value){
    machineWasEnabled=machine.enabled;
    machine.enabled=false;
    previousTimeScale=Time.timeScale;
    Time.timeScale=0;
   }else{
    list.StopMovement();
    achievements.gameObject.SetActive(false);
    Time.timeScale=previousTimeScale;
    machine.enabled=machineWasEnabled;
   }
   blocker.gameObject.SetActive(value);
   modal.gameObject.SetActive(value);
   previewCamera.gameObject.SetActive(value);
   if(value){
    blocker.SetAsLastSibling();
    modal.SetAsLastSibling();
    LayoutCards();
    Select(SelectedIndex);
   }
  }
  public void Select(int index){
   SelectedIndex=Mathf.Clamp(index,0,models.Length-1);
   if(preview){preview.gameObject.SetActive(false);Destroy(preview.gameObject);}
   var body=models[SelectedIndex];var identity=body.GetComponent<PrizeIdentity>();
   bool unlocked=receiver.Store!=null&&receiver.Store.CountFor(identity.SpeciesId)>0;
   preview=CreatePreviewModel(body,unlocked);
   caption.text=unlocked?KoreanUi.PrizeName(identity.SpeciesId,identity.displayName)+"  /  "+receiver.Store.CountFor(identity.SpeciesId):"아직 이 인형을 뽑지 못했어요.";
   Refresh();
  }
  private void CreatePreviewRig(){
   stage=new GameObject("Collection preview stage").transform;stage.position=new Vector3(1000,1000,1000);
   var cameraObject=new GameObject("Collection preview camera",typeof(Camera));cameraObject.transform.SetParent(stage,false);previewCamera=cameraObject.GetComponent<Camera>();previewCamera.clearFlags=CameraClearFlags.SolidColor;previewCamera.backgroundColor=new Color(.19f,.12f,.22f);previewCamera.cullingMask=1<<30;previewCamera.orthographic=true;previewCamera.orthographicSize=.21f;
   // The preview camera sits one unit from the model. Keep the depth range tight
   // so small facial details stay distinct from the plush surface in a 16-bit target.
   previewCamera.nearClipPlane=.5f;
   previewCamera.farClipPlane=1.5f;
   texture=new RenderTexture(384,384,16);texture.Create();previewCamera.targetTexture=texture;
   previewCamera.transform.localPosition=new Vector3(0,.08f,-1);previewCamera.transform.LookAt(stage.position+Vector3.up*.08f);
   var lamp=new GameObject("Preview lamp",typeof(Light));lamp.transform.SetParent(stage,false);lamp.transform.localPosition=new Vector3(-.3f,.5f,-.5f);lamp.transform.LookAt(stage.position+Vector3.up*.08f);var light=lamp.GetComponent<Light>();light.type=LightType.Spot;light.spotAngle=70;light.range=3;light.intensity=1.3f;light.cullingMask=1<<30;
  }
  private Transform CreatePreviewModel(Rigidbody body,bool showMaterials){
   var model=new GameObject("Preview model").transform;model.SetParent(stage,false);
   // Read positions and rotations from the same displayed pose, even during physics interpolation.
   var inverseRotation=Quaternion.Inverse(body.transform.rotation);
   foreach(var source in body.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled)) {var filter=source.GetComponent<MeshFilter>();if(!filter||!filter.sharedMesh)continue;var part=new GameObject(source.name,typeof(MeshFilter),typeof(MeshRenderer));part.layer=30;part.transform.SetParent(model,false);part.transform.localPosition=body.transform.InverseTransformPoint(source.transform.position);part.transform.localRotation=inverseRotation*source.transform.rotation;part.transform.localScale=source.transform.lossyScale;part.GetComponent<MeshFilter>().sharedMesh=filter.sharedMesh;part.GetComponent<Renderer>().sharedMaterials=showMaterials?source.sharedMaterials:Enumerable.Repeat(silhouette,source.sharedMaterials.Length).ToArray();}
   model.localRotation=Quaternion.Euler(0,-20,0);
   return model;
  }
#if UNITY_EDITOR
  public void CaptureCatalogPreviewInEditMode(System.Action<string,Transform,Camera> capture){
   if(Application.isPlaying||stage)throw new System.InvalidOperationException("Use a fresh scene in Edit Mode.");
   try{
    CreatePreviewRig();
    foreach(var body in models){
     preview=CreatePreviewModel(body,true);
     try{capture(body.GetComponent<PrizeIdentity>().SpeciesId,preview,previewCamera);}
     finally{DestroyImmediate(preview.gameObject);preview=null;}
    }
   }
   finally{
    if(stage){DestroyImmediate(stage.gameObject);stage=null;}
    if(texture){texture.Release();DestroyImmediate(texture);texture=null;}
   }
  }
#endif
  public void Rotate(float delta){if(preview)preview.Rotate(Vector3.up,-delta*.4f,Space.World);}
  public void Refresh(){
   if(cards==null)return;
   for(int i=0;i<models.Length;i++){
    var card=cards[i];
    card.border.color=i==SelectedIndex?new Color(.99f,.72f,.43f):new Color(.38f,.24f,.38f);
    var id=models[i].GetComponent<PrizeIdentity>();
    int count=receiver.Store?.CountFor(id.SpeciesId)??0;
    if(count==card.count)continue;
    card.count=count;
    card.name.text=count>0?KoreanUi.PrizeName(id.SpeciesId,id.displayName):KoreanUi.Undiscovered;
    card.name.color=count>0?LabelColor:UndiscoveredColor;
    card.quantity.text=count>0?count.ToString():"";
    card.icon.enabled=card.thumbnail&&card.thumbnail.IsCreated()&&card.thumbnailUnlocked==(count>0);
   }
  }
  private void RenderNextThumbnail(){
   if(thumbnailRenderingFailed)return;
   for(int n=0;n<cards.Length;n++){
    int index=(thumbnailCursor+n)%cards.Length;
    var card=cards[index];
    bool unlocked=card.count>0;
    if(card.thumbnail&&card.thumbnail.IsCreated()&&card.thumbnailUnlocked==unlocked)continue;
    thumbnailCursor=(index+1)%cards.Length;
    Transform model=null;
    try{
     if(!card.thumbnail)card.thumbnail=new RenderTexture(128,128,16);
     if(!card.thumbnail.IsCreated()&&!card.thumbnail.Create())
      throw new System.InvalidOperationException("Could not allocate the catalog thumbnail.");
     var request=new UniversalRenderPipeline.SingleCameraRequest{destination=card.thumbnail};
     if(!RenderPipeline.SupportsRenderRequest(previewCamera,request))
      throw new System.InvalidOperationException("The preview camera does not support catalog thumbnail rendering.");
     // Reuse the preview camera without replacing its model or changing its rotation.
     preview.gameObject.SetActive(false);
     model=CreatePreviewModel(models[index],unlocked);
     RenderPipeline.SubmitRenderRequest(previewCamera,request);
     card.thumbnailUnlocked=unlocked;
     card.icon.texture=card.thumbnail;
     card.icon.enabled=true;
    }
    catch(System.Exception error){
     thumbnailRenderingFailed=true;
     Debug.LogWarning("Catalog thumbnails unavailable: "+error.Message);
    }
    finally{
     if(model){model.gameObject.SetActive(false);Destroy(model.gameObject);}
     if(preview)preview.gameObject.SetActive(true);
    }
    return;
   }
  }
  private void Update(){
   if(comboText){comboText.transform.parent.gameObject.SetActive(combo.Remaining>0);comboText.text=combo.Remaining>0?(combo.Chain.Count>1?combo.Chain.Count+" 연속 획득":"다음 인형")+"  "+combo.Remaining.ToString("0.0")+"초":"";}
   if(IsOpen){
    if(achievements.gameObject.activeSelf)RefreshAchievements();
    else{LayoutCards();Refresh();RenderNextThumbnail();}
   }
  }
  private void OnDestroy(){
   if(IsOpen)Time.timeScale=previousTimeScale;
   if(stage)Destroy(stage.gameObject);
   if(texture){texture.Release();Destroy(texture);}
   if(silhouette)Destroy(silhouette);
   if(cards!=null)foreach(var card in cards)
    if(card.thumbnail){card.thumbnail.Release();Destroy(card.thumbnail);}
  }
 }
 public sealed class BookModelDrag : MonoBehaviour,IDragHandler {public CollectionBook book;public void OnDrag(PointerEventData e)=>book.Rotate(e.delta.x);}
}
