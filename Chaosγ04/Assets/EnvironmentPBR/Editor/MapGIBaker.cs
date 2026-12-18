using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Chaos.EnvironmentPBR
{
    public static class MapGIBaker
    {
        const string Root = "Assets/EnvironmentPBR/";
        const int X=64, Y=14, Z=88, W=X*6;
        const int NX=X*3+64, NY=Y*3+72, NZ=Z*3+64;
        static readonly Vector3 Origin = new Vector3(-14.7f,-.1f,-30.3f);
        static readonly Vector3 Pad = new Vector3(32,4,32);
        const float Cell = .2f;

        [MenuItem("Tools/环境 PBR/重新烘焙 Map001 三套间接光")]
        public static void Bake()
        {
            var controller = RenderSettings.sun ? RenderSettings.sun.GetComponent<EnvironmentLightingController>() : null;
            var root = GameObject.Find("场景");
            if (!root || !controller || root.scene != controller.gameObject.scene || Application.isPlaying)
                throw new InvalidOperationException("请在编辑模式下打开 Map001。");
            var cs = AssetDatabase.LoadAssetAtPath<ComputeShader>(Root+"Editor/MapGI.compute");
            int kernel = cs.FindKernel("Integrate");
            var colors = new Color32[NX*NY*NZ];
            var glow = new Color32[colors.Length];
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>())
                Rasterize(mesh, colors, glow);
            var surface = Volume(colors);
            var emission = Volume(glow);
            var a = Target();
            var b = Target();
            try
            {
                cs.SetInts("Grid",X,Y,Z);
                cs.SetInts("Size",NX,NY,NZ);
                cs.SetInts("Padding",(int)Pad.x,(int)Pad.y,(int)Pad.z);
                cs.SetTexture(kernel,"Surface",surface);
                cs.SetTexture(kernel,"Glow",emission);
                foreach(var p in new[]{controller.afternoon,controller.clearDay,controller.sunset})
                {
                    cs.SetVector("Sun",Quaternion.Euler(p.elevation,p.azimuth,0)*Vector3.back);
                    cs.SetVector("Power",p.sunlight.linear*p.intensity);
                    cs.SetVector("Sky",p.skyFill.linear);
                    cs.SetVector("Horizon",p.horizonFill.linear);
                    cs.SetVector("Ground",p.groundFill.linear);
                    for(int bounce=0;bounce<2;bounce++)
                    {
                        cs.SetInt("Bounce",bounce);
                        cs.SetTexture(kernel,"Previous",bounce==0?b:a);
                        cs.SetTexture(kernel,"Output",bounce==0?a:b);
                        for(int slice=0;slice<Z;slice+=4)
                        {
                            cs.SetInt("Slice",slice);
                            cs.Dispatch(kernel,X/4,Y/2,1);
                        }
                    }
                    var read=AsyncGPUReadback.Request(b,0);
                    read.WaitForCompletion();
                    if(read.hasError) throw new InvalidOperationException("GI readback failed");
                    string path=Root+"Lighting/Indirect/"+p.name+".asset";
                    var tex=AssetDatabase.LoadAssetAtPath<Texture3D>(path);
                    bool create=!tex;
                    if(create) tex=new Texture3D(W,Y,Z,TextureFormat.RGBAHalf,false);
                    tex.wrapMode=TextureWrapMode.Clamp;
                    tex.filterMode=FilterMode.Bilinear;
                    var all=new ushort[W*Y*Z*4];
                    if(read.layerCount==1) read.GetData<ushort>().CopyTo(all);
                    else for(int z=0;z<Z;z++) Unity.Collections.NativeArray<ushort>.Copy(read.GetData<ushort>(z),0,all,z*W*Y*4,W*Y*4);
                    if(Array.FindIndex(all,v=>v!=0)<0) throw new InvalidOperationException("Empty GI");
                    tex.SetPixelData(all,0);
                    tex.Apply(false,false);
                    if(create) AssetDatabase.CreateAsset(tex,path);
                    else EditorUtility.SetDirty(tex);
                    p.indirect=tex;
                    p.probeOrigin=Origin;
                    p.spacing=3*Cell;
                    EditorUtility.SetDirty(p);
                    Debug.Log("GI baked "+p.name+" "+tex.GetPixel(23,3,44));
                }
                AssetDatabase.SaveAssets();
                controller.Apply();
            }
            finally
            {
                Object.DestroyImmediate(surface); Object.DestroyImmediate(emission);
                a.Release(); b.Release();
                Object.DestroyImmediate(a); Object.DestroyImmediate(b);
            }
        }

        static RenderTexture Target()
        {
            var rt=new RenderTexture(W,Y,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear)
                {dimension=TextureDimension.Tex3D,volumeDepth=Z,enableRandomWrite=true};
            rt.Create();
            return rt;
        }

        static Texture3D Volume(Color32[] pixels)
        {
            var t=new Texture3D(NX,NY,NZ,UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm,UnityEngine.Experimental.Rendering.TextureCreationFlags.None);
            t.SetPixels32(pixels);
            t.Apply(false,true);
            return t;
        }

        // Read imported textures through the GPU, without changing source import settings.
        static Color[] Pixels(Texture source)
        {
            const int size=256;
            var old=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(size,size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var temp=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
            try
            {
                Graphics.Blit(source?source:Texture2D.whiteTexture,rt);
                RenderTexture.active=rt;
                temp.ReadPixels(new Rect(0,0,size,size),0,0);
                return temp.GetPixels();
            }
            finally
            {
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(temp);
            }
        }

        static void Rasterize(MeshRenderer r,Color32[] colors,Color32[] glow)
        {
            if(!r.enabled || !r.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) return;
            var mesh=filter.sharedMesh;
            var pos=mesh.vertices;
            var uv=mesh.uv;
            if(uv.Length!=pos.Length) return;
            for(int i=0;i<pos.Length;i++)
                pos[i]=(r.transform.TransformPoint(pos[i])-Origin)/Cell+Pad+Vector3.one*1.5f;
            var mats=r.sharedMaterials;
            for(int sub=0;sub<Math.Min(mesh.subMeshCount,mats.Length);sub++)
            {
                var m=mats[sub];
                if(!m || !m.HasProperty("_BaseMap") || m.renderQueue>=3000) continue;
                var paint=Pixels(m.GetTexture("_BaseMap"));
                var scale=m.GetTextureScale("_BaseMap");
                var offset=m.GetTextureOffset("_BaseMap");
                var tint=m.GetColor("_BaseColor").linear;
                float opacity=tint.a;
                float cutoff=m.IsKeywordEnabled("_ALPHATEST_ON") && m.HasProperty("_Cutoff")
                    ? m.GetFloat("_Cutoff") : 0f;
                float metal=m.HasProperty("_MetalBase")?m.GetFloat("_MetalBase"):0;
                tint*=.84f*(1-metal);
                var power=m.GetColor("_EmissionColor");
                var lit=power.maxColorComponent>0?Pixels(m.GetTexture("_EmissionMap")):null;
                var indices=mesh.GetTriangles(sub);
                for(int t=0;t<indices.Length;t+=3)
                {
                    int i=indices[t],j=indices[t+1],k=indices[t+2];
                    Vector3 ab=pos[j]-pos[i],ac=pos[k]-pos[i];
                    int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(ab.magnitude,ac.magnitude)*1.65f));
                    for(int u=0;u<=steps;u++)
                    for(int v=0;v<=steps-u;v++)
                    {
                        float f=(float)u/steps,g=(float)v/steps;
                        var q=pos[i]+ab*f+ac*g;
                        if(q.x<0 || q.x>=NX || q.y<0 || q.y>=NY || q.z<0 || q.z>=NZ) continue;
                        int index=(int)q.x+NX*((int)q.y+NY*(int)q.z);
                        var st=Vector2.Scale(uv[i]*(1-f-g)+uv[j]*f+uv[k]*g,scale)+offset;
                        int pixel=(Mathf.FloorToInt(st.x*256)&255)+256*(Mathf.FloorToInt(st.y*256)&255);
                        if(paint[pixel].a*opacity < cutoff) continue;
                        var c=paint[pixel]*tint;
                        c.a=1;
                        colors[index]=c;
                        glow[index]=lit!=null?lit[pixel]*power/3f:Color.black;
                    }
                }
            }
        }
    }
}


