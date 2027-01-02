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
ShaderUtil.allowAsyncCompilation=false;
var globe=rs.First(r=>r.name.EndsWith("物地球")).sharedMaterial;
globe.SetFloat("_Metallic",0);globe.SetFloat("_Smoothness",.25f);globe.SetFloat("_RoughnessWeight",0);globe.SetColor("_EmissionColor",new Color(.24f,3.9f,8f));EditorUtility.SetDirty(globe);AssetDatabase.SaveAssets();
var cam=all.First(x=>x.name=="Main Camera").GetComponent<Camera>();
cam.orthographicSize=10.5f;cam.transform.position=new Vector3(1,2,-2)-cam.transform.forward*36;
var rt=new RenderTexture(1536,864,24);
cam.targetTexture=rt;cam.Render();cam.Render();RenderTexture.active=rt;
var pic=new Texture2D(1536,864,TextureFormat.RGB24,false);
pic.ReadPixels(new Rect(0,0,1536,864),0,0);pic.Apply();
File.WriteAllBytes("MapBackup/Preview.png",pic.EncodeToPNG());RenderTexture.active=null;cam.targetTexture=null;
}}
