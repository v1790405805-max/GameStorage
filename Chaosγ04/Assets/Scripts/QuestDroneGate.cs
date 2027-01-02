using System.Collections.Generic;
using UnityEngine;

// A single physical pair serves both quest gates.
public sealed class QuestDroneGate : MonoBehaviour
{
    public BattleQuestManager quests;
    public Transform[] bodies, rotors;
    public Renderer banner;
    public Vector3 lower, upper;
    public float lowerWidth=2.56f, upperWidth=6.4f;
    public CellManager[] stairs, passage;
    [Min(.1f)] public float dropHeight=10, descent=1.25f, settle=.85f, unfold=.65f, rise=.85f;
    public float rotorRPM=650;
    [Range(.2f,1.6f)] public float bannerHeight=1.05f;
    MaterialPropertyBlock props;
    Quaternion[] rest;
    float spin, elapsed, hover;
    int location, desired;
    enum Motion { Idle, Drop, Bounce, Open, Hold, Close, Lift }
    Motion state;
    float amount, altitude, startAmount, startHeight;

    Renderer rightHalf;
    float phase;
    static QuestDroneGate active;
    public static int Revision { get; private set; }
    readonly HashSet<CellManager> restricted = new HashSet<CellManager>();

    public static bool Restricted(CellManager cell) =>
        cell && (cell.QuestGateBlocked || (active && active.restricted.Contains(cell)));

    // Compare terrain connectivity with and without this gate, ignoring transient occupants.
    void RefreshRegion(){
        restricted.Clear();
        Revision++;
        if(desired==0){if(active==this)active=null;return;}
        active=this;
        var grid=FindFirstObjectByType<GridManager>();
        if(!grid)return;
        grid.EnsureGridSystemInitialized();
        var entry=desired==2?stairs[0]:passage[0];
        var (x,z)=grid.GetCellGridPosition(entry);
        int nearX=x+(desired==2?-1:1);
        CellManager start=null;
        foreach(var c in grid.GetCellManagersInColumn(nearX,z))
            if(c && !c.BlocksPlayer && RangeSystem.CanConnectAcrossLayers(grid,entry,c)){start=c;break;}
        if(!start)return;
        var open=Flood(grid,start,false);
        open.ExceptWith(Flood(grid,start,true));
        restricted.UnionWith(open);
    }
    static HashSet<CellManager> Flood(GridManager grid,CellManager start,bool closed){
        var seen=new HashSet<CellManager>{start};
        var queue=new Queue<CellManager>();
        queue.Enqueue(start);
        var dirs=new[]{Vector2Int.left,Vector2Int.right,Vector2Int.up,Vector2Int.down};
        while(queue.Count>0){
            var current=queue.Dequeue();
            var (x,z)=grid.GetCellGridPosition(current);
            foreach(var d in dirs)
                foreach(var c in grid.GetCellManagersInColumn(x+d.x,z+d.y)){
                    if(!c || c.AccessState!=CellAccessState.Normal || (closed && c.QuestGateBlocked))continue;
                    if(!RangeSystem.CanConnectAcrossLayers(grid,current,c) || !seen.Add(c))continue;
                    queue.Enqueue(c);
                }
        }
        return seen;
    }
    void Awake(){
        rightHalf=Instantiate(banner,banner.transform.parent);
        rightHalf.name="滚动全息横幅 · 右半";
        props=new MaterialPropertyBlock();
        rest=new[]{rotors[0].rotation,rotors[1].rotation};
    }
    void OnEnable(){ SetVisible(false); }
    void OnDisable(){
        Block(stairs,false); Block(passage,false);
        desired=0;RefreshRegion();
        SetVisible(false); location=desired=0; state=Motion.Idle;
    }
    void SetVisible(bool on){
        foreach(var t in bodies)if(t)t.gameObject.SetActive(on);
        foreach(var t in rotors)if(t)t.gameObject.SetActive(on);
        if(banner)banner.gameObject.SetActive(false);
        if(rightHalf)rightHalf.gameObject.SetActive(false);
    }
    static void Block(CellManager[] cells,bool on){
        if(cells!=null)foreach(var cell in cells)if(cell)cell.QuestGateBlocked=on;
    }
    void Update(){
        if(quests) Tick(quests.CurrentQuestStage, Time.deltaTime);
    }
    void Enter(Motion next){
        state=next;elapsed=0;startAmount=amount;startHeight=altitude;
    }
    public void Tick(int stage,float dt){
        int next=stage==2||stage==3?stage:0;
        if(next!=desired){
            desired=next;
            Block(stairs,desired==2);Block(passage,desired==3);
            RefreshRegion();
        }
        if(location==0){
            if(desired==0)return;
            phase=0;location=desired;altitude=dropHeight;amount=hover=0;
            SetVisible(true);Enter(Motion.Drop);
        }
        if(location!=desired && state!=Motion.Close && state!=Motion.Lift)
            Enter(amount>0?Motion.Close:Motion.Lift);
        elapsed+=dt;
        float T(float duration)=>Mathf.Clamp01(elapsed/Mathf.Max(.01f,duration));
        switch(state){
            case Motion.Drop:
                float d=T(descent);
                altitude=Mathf.Lerp(dropHeight,-.12f,Mathf.SmoothStep(0,1,d));
                if(d>=1)Enter(Motion.Bounce);break;
            case Motion.Bounce:
                float b=T(settle);
                altitude=-.12f*Mathf.Cos(2*Mathf.PI*b)*(1-b);
                if(b>=1)Enter(Motion.Open);break;
            case Motion.Open:
                amount=Mathf.SmoothStep(0,1,T(unfold));
                if(amount>=1)Enter(Motion.Hold);break;
            case Motion.Hold:
                phase=Mathf.Repeat(phase+dt*banner.sharedMaterial.GetFloat("_ScrollSpeed"),1f);
                hover+=dt;altitude=.035f*Mathf.Sin(hover*2.3f);break;
            case Motion.Close:
                amount=startAmount*(1-Mathf.SmoothStep(0,1,T(unfold*.65f)));
                if(amount<=0)Enter(Motion.Lift);break;
            case Motion.Lift:
                float a=T(rise);altitude=Mathf.Lerp(startHeight,dropHeight,a*a);
                if(a>=1){SetVisible(false);location=0;Enter(Motion.Idle);return;}break;
        }
        Vector3 center=(location==2?lower:upper)+Vector3.up*altitude;
        float span=location==2?lowerWidth:upperWidth;
        spin=Mathf.Repeat(spin+dt*rotorRPM*6,360);
        for(int i=0;i<2;i++){
            int side=i==0?1:-1;
            bodies[i].position=center+Vector3.forward*(side*span*.5f)+Vector3.up*.05f;
            rotors[i].position=bodies[i].position+Vector3.up*.85f;
            rotors[i].rotation=Quaternion.AngleAxis(side*spin,Vector3.up)*rest[i];
        }
        bool visible=amount>.001f;
        banner.gameObject.SetActive(visible);
        rightHalf.gameObject.SetActive(visible);
        if(!visible)return;
        var tex=banner.sharedMaterial.GetTexture("_BaseMap");
        float u=span*tex.height/(bannerHeight*tex.width);
        float half=amount*.5f;
        // Keep the outer edges fixed and reveal a continuous, full-size image.
        props.SetFloat("_ScrollSpeed",0);
        for(int i=0;i<2;i++){
            var part=i==0?banner:rightHalf;
            float left=i==0?0:1-half;
            part.transform.position=center+part.transform.right*((left+half*.5f-.5f)*span);
            part.transform.localScale=new Vector3(span*half,bannerHeight,1);
            props.SetVector("_BaseMap_ST",new Vector4(u*half,1,.5f+u*(left-.5f)+phase,0));
            part.SetPropertyBlock(props);
        }
    }
}
