using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
using System.IO;
using System.Collections.Generic;
public static class MapSetup {
public static void Run(){
var scene=EditorSceneManager.OpenScene("Assets/Scenes_Chaos/2_Battle_Scene_Map001.unity");
var all=scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<Transform>(true)).ToArray();
var rs=all.Select(o=>o.GetComponent<MeshRenderer>()).Where(r=>r && AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>()?.sharedMesh).Contains("场景ver12")).ToArray();
Test(all.Single(t=>t.GetComponent<QuestDroneGate>()).GetComponent<QuestDroneGate>());}
static void Test(QuestDroneGate g){
typeof(QuestDroneGate).GetMethod("Awake",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(g,null);
ShaderUtil.allowAsyncCompilation=false;
var cam=GameObject.Find("Main Camera").GetComponent<Camera>();
void Step(int s,int n){for(int i=0;i<n;i++)g.Tick(s,1f/60);}
void Check(bool ok){if(!ok)throw new System.Exception("Gate test");}
void Pic(int s){
cam.orthographicSize=s==2?2.15f:3.55f;cam.transform.rotation=Quaternion.Euler(23,69,0);cam.transform.position=g.banner.transform.position-cam.transform.forward*9;cam.nearClipPlane=.02f;cam.farClipPlane=100;cam.cullingMask=-1;cam.ResetProjectionMatrix();Debug.Log("Banner "+g.banner.bounds+" "+cam.transform.position);
var rt=new RenderTexture(900,440,24);cam.targetTexture=rt;cam.Render();cam.Render();RenderTexture.active=rt;
var pic=new Texture2D(900,440,TextureFormat.RGB24,false);pic.ReadPixels(new Rect(0,0,900,440),0,0);pic.Apply();
File.WriteAllBytes("MapBackup/Gate/Stage"+s+".png",pic.EncodeToPNG());RenderTexture.active=null;cam.targetTexture=null;}
Step(1,3);Check(!g.bodies[0].gameObject.activeSelf);
Step(2,45);Check(g.stairs[0].BlocksPlayer&&!g.banner.gameObject.activeSelf);
Step(2,160);Check(g.banner.gameObject.activeSelf);Pic(2);
Step(3,34);Check(!g.banner.gameObject.activeSelf&&!g.stairs[0].BlocksPlayer&&g.passage.All(x=>x.BlocksPlayer));
Step(3,265);Check(g.banner.gameObject.activeSelf);Pic(3);
Step(4,110);Check(!g.bodies[0].gameObject.activeSelf&&g.passage.All(x=>!x.BlocksPlayer));
Debug.Log("Gate test passed");}}
