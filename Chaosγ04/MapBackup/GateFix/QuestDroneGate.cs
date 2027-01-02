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

    void Awake(){
        props=new MaterialPropertyBlock();
        rest=new[]{rotors[0].rotation,rotors[1].rotation};
    }
    void OnEnable(){ SetVisible(false); }
    void OnDisable(){
        Block(stairs,false); Block(passage,false);
        SetVisible(false); location=desired=0; state=Motion.Idle;
    }
    void SetVisible(bool on){
        foreach(var t in bodies)t.gameObject.SetActive(on);
        foreach(var t in rotors)t.gameObject.SetActive(on);
        banner.gameObject.SetActive(false);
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
        }
        if(location==0){
            if(desired==0)return;
            location=desired;altitude=dropHeight;amount=hover=0;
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
        banner.gameObject.SetActive(amount>.001f);
        if(amount<=.001f)return;
        var t=banner.transform;
        t.position=center;t.localScale=new Vector3(span*amount,bannerHeight,1);
        var tex=banner.sharedMaterial.GetTexture("_BaseMap");
        float u=span*amount*tex.height/(bannerHeight*tex.width);
        props.SetVector("_BaseMap_ST",new Vector4(u,1,.5f-.5f*u,0));
        banner.SetPropertyBlock(props);
    }
}
