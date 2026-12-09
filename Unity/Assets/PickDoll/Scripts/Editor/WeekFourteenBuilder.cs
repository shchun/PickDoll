using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;

namespace PickDoll.Editor
{
    public static class WeekFourteenBuilder
    {
        public const string ScenePath = "Assets/PickDoll/Scenes/Week14.unity";
        const string Root = "Assets/PickDoll/Art/Week14";
        static string Geometry() => string.Join("\n", UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsSortMode.None).Select(c => c.name+"|"+c.bounds.center.ToString("F5")+"|"+c.bounds.size.ToString("F5")+"|"+c.enabled).OrderBy(x=>x));
        public static void Generate()
        {
            var scene = EditorSceneManager.OpenScene(WeekThirteenBuilder.ScenePath);
            Physics.SyncTransforms(); string geometry = Geometry();
            var cycle = UnityEngine.Object.FindAnyObjectByType<ClawCycle>();
            var presentation = cycle.gameObject.AddComponent<CabinetPresentation>();
            presentation.machine=cycle.machine; presentation.cycle=cycle;
            presentation.feedback=cycle.GetComponent<AcquisitionFeedback>();
            presentation.stick=VisualControl("Joystick");
            presentation.cap=VisualControl("Joystick Cap");
            presentation.button=VisualControl("Pick Button");
            var strips=UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r=>r.name=="Warm continuous diffuser").ToArray();
            presentation.diffusers=strips;
            var led = Material("Soft covered LED",new Color(.94f,.78f,.83f));
            led.EnableKeyword("_EMISSION");led.SetColor("_EmissionColor",new Color(.36f,.15f,.22f));
            foreach(var strip in strips)strip.sharedMaterial=led;
            var pink=Material("Candy pink shell",new Color(.82f,.47f,.58f));
            foreach(var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if(new[]{"Rounded lower side","Rounded rear shell","Small right cheek","Left outlet cheek"}.Contains(r.name))r.sharedMaterial=pink;
            var ringObject=new GameObject("Week14 aim ring");ringObject.transform.SetParent(cycle.machine.aimMarker,false);
            var ring=ringObject.AddComponent<LineRenderer>();ring.useWorldSpace=false;ring.loop=true;ring.positionCount=48;ring.widthMultiplier=.0025f;ring.numCornerVertices=2;
            ring.sharedMaterial=Material("Aim ring",Color.white,"Universal Render Pipeline/Unlit");
            for(int i=0;i<48;i++){float angle=i*Mathf.PI*2/48;ring.SetPosition(i,new Vector3(Mathf.Cos(angle)*.042f,.004f,Mathf.Sin(angle)*.042f));}
            ring.shadowCastingMode=ShadowCastingMode.Off;ring.receiveShadows=false;presentation.aimRing=ring;
            var mascot=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/mascot.png");
            cycle.GetComponent<StartupSplash>().mascot=mascot;
            var panel=Material("Mascot panel",Color.white,"Universal Render Pipeline/Unlit");panel.mainTexture=mascot;
            panel.SetFloat("_Surface",1);panel.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);panel.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);panel.SetFloat("_ZWrite",0);panel.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");panel.renderQueue=3000;
            foreach(float side in new[]{-1f,1f})
            {
                var decal=new GameObject("Week14 side mascot",typeof(MeshFilter),typeof(MeshRenderer));
                var template=GameObject.CreatePrimitive(PrimitiveType.Quad);decal.GetComponent<MeshFilter>().sharedMesh=template.GetComponent<MeshFilter>().sharedMesh;UnityEngine.Object.DestroyImmediate(template);
                decal.transform.position=new Vector3(side*.525f,.31f,-.10f);decal.transform.rotation=Quaternion.Euler(0,side>0?-90:90,0);decal.transform.localScale=Vector3.one*.34f;
                var renderer=decal.GetComponent<Renderer>();renderer.sharedMaterial=panel;renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            var icon=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/icon.png");
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown,new[]{icon});
            foreach(var kind in PlayerSettings.GetSupportedIconKindsForPlatform(BuildTargetGroup.Android))
            {
                var slots=PlayerSettings.GetPlatformIcons(UnityEditor.Build.NamedBuildTarget.Android,kind);
                foreach(var slot in slots)
                    if(slot.minLayerCount>1){var layers=new Texture2D[Math.Min(3,slot.maxLayerCount)];layers[0]=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/icon-background.png");layers[1]=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/icon-foreground.png");if(layers.Length>2)layers[2]=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/icon-monochrome.png");slot.SetTextures(layers);}else slot.SetTexture(icon);
                PlayerSettings.SetPlatformIcons(UnityEditor.Build.NamedBuildTarget.Android,kind,slots);
            }
            Physics.SyncTransforms();if(geometry!=Geometry())throw new Exception("Cosmetics changed collision geometry");
            PlayerSettings.bundleVersion="0.14.0";PlayerSettings.Android.bundleVersionCode=18;
            EditorSceneManager.SaveScene(scene,ScenePath);EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(ScenePath,true)};AssetDatabase.SaveAssets();
            Debug.Log("PICKDOLL_WEEK14_SCENE_READY");
        }
        static Transform VisualControl(string name)
        {
            var source=GameObject.Find(name);var visual=new GameObject(name+" animated visual",typeof(MeshFilter),typeof(MeshRenderer));
            visual.transform.SetParent(source.transform.parent,false);visual.transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);visual.transform.localScale=source.transform.localScale;
            visual.GetComponent<MeshFilter>().sharedMesh=source.GetComponent<MeshFilter>().sharedMesh;
            visual.GetComponent<Renderer>().sharedMaterials=source.GetComponent<Renderer>().sharedMaterials;
            source.GetComponent<Renderer>().enabled=false;return visual.transform;
        }
        static Material Material(string name,Color color,string shader="Universal Render Pipeline/Lit")
        {
            string path=Root+"/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(Shader.Find(shader));AssetDatabase.CreateAsset(mat,path);}mat.color=color;
            if(mat.HasProperty("_Smoothness"))mat.SetFloat("_Smoothness",.15f);EditorUtility.SetDirty(mat);return mat;
        }
        public static void Check(){Generate();WeekFourteenDiagnostics.ValidateChute();WeekFourteenDiagnostics.ValidateStability();Debug.Log("PICKDOLL_WEEK14_VALIDATION_PASS");if(Application.isBatchMode)EditorApplication.Exit(0);}
        public static void BuildAll(){BuildWindows();BuildAndroid();}
        public static void BuildWindows()=>Build(BuildTarget.StandaloneWindows64,"Builds/Week14/Windows/PickDoll.exe");
        public static void BuildAndroid(){PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android,false);PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,new[]{GraphicsDeviceType.OpenGLES3});EditorUserBuildSettings.buildAppBundle=false;Build(BuildTarget.Android,"Builds/Week14/Android/PickDoll-week14.apk");}
        static void Build(BuildTarget target,string path){Generate();Directory.CreateDirectory(Path.GetDirectoryName(path));var result=BuildPipeline.BuildPlayer(new[]{ScenePath},path,target,BuildOptions.Development);if(result.summary.result!=BuildResult.Succeeded)throw new Exception("Week14 build failed");Debug.Log(target==BuildTarget.Android?"PICKDOLL_WEEK14_ANDROID_READY":"PICKDOLL_WEEK14_WINDOWS_READY");}
    }
}
