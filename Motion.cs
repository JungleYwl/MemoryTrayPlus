using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class MemoryTray {
    public enum MotionChoice { 轻柔, 跟随系统, 关闭 }
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    static extern bool ReadUiFlag(uint action,uint size,out int enabled,uint flags);
    bool exerciseMotion;
    bool Animate {
        get {
            if(ending||test&&!exerciseMotion||opt.交互动效==MotionChoice.关闭)return false;
            if(opt.交互动效==MotionChoice.轻柔)return true;
            int enabled;
            return ReadUiFlag(0x1042,0,out enabled,0)&&enabled!=0; // SPI_GETCLIENTAREAANIMATION
        }
    }
    void AddMotionMenu(ToolStripMenuItem group){
        var effects=new ToolStripMenuItem("交互动效");
        foreach(MotionChoice value in Enum.GetValues(typeof(MotionChoice))){
            var choice=new ToolStripMenuItem(value.ToString()){Tag=value};
            choice.Click+=(s,e)=>{
                opt.交互动效=value;
                if(!Animate)FinishAnimations();
                Save();
            };
            effects.DropDownItems.Add(choice);
        }
        effects.DropDownOpening+=(s,e)=>{
            foreach(ToolStripMenuItem it in effects.DropDownItems)it.Checked=(MotionChoice)it.Tag==opt.交互动效;
        };
        group.DropDownItems.Add(effects);
    }

    // All interactive surfaces share one UI-thread timer. No wake-ups between transitions.
    readonly Timer frames=new Timer{Interval=15};
    readonly List<Tween> running=new List<Tween>();
    Tween resize,turn,previewFade,rotation;
    Touch panelTouch,flyTouch;
    void InitMotion(){
        frames.Tick+=(s,e)=>Advance(Now);
        panelTouch=new Touch(this,panel,6);flyTouch=new Touch(this,fly,6);
        resize=new Tween(this,panel,ResizeFrame);
        turn=new Tween(this,panel);
        rotation=new Tween(this,panel);
        previewFade=new Tween(this,fly,x=>{
            fly.Opacity=x;
            if(x==0&&fly.Visible){fly.Hide();flyTouch.Clear();}
        });
    }
    void Advance(double now){
        for(int i=running.Count-1;i>=0;i--){
            if(i<running.Count)running[i].Step(now);
        }
        if(running.Count==0)frames.Stop();
    }
    void FinishAnimations(){
        while(running.Count!=0){
            Tween t=running[running.Count-1];t.Snap(t.Goal);
        }
        frames.Stop();
    }
    static float Ease(float x){return x*x*(3-2*x);}
    static int Lerp(int a,int b,float t){return a+(int)Math.Round((b-a)*t);}
    static Color Mix(Color a,Color b,float t){
        return Color.FromArgb(Lerp(a.A,b.A,t),Lerp(a.R,b.R,t),Lerp(a.G,b.G,t),Lerp(a.B,b.B,t));
    }
    sealed class Tween {
        readonly MemoryTray app;
        readonly Control view;
        readonly Action<float> apply;
        double began,duration;
        float from;
        public float Value{get;private set;}
        public float Goal{get;private set;}
        public bool Active{get{return duration>0;}}
        public Tween(MemoryTray app,Control view,Action<float> apply=null){
            this.app=app;this.view=view;this.apply=apply;
        }
        void Paint(){
            if(view.IsDisposed||view.Disposing)return;
            if(apply!=null)apply(Value);
            else view.Invalidate();
        }
        public void Stop(){
            if(Active){duration=0;app.running.Remove(this);}
        }
        public void Snap(float target){
            Stop();Value=Goal=target;Paint();
        }
        public void To(float target,int ms,float immediate=0){
            if(Goal==target)return;
            if(!app.Animate||view.IsDisposed||!view.Visible||ms<=0||Value==target){Snap(target);return;}
            if(!Active)app.running.Add(this);
            from=Value=Value+(target-Value)*immediate;
            Goal=target;began=app.Now;duration=ms/1000.0;
            app.frames.Start();Paint();
        }
        public void Step(double now){
            if(!Active)return;
            double t=(now-began)/duration;
            if(t>=1||view.IsDisposed||!view.Visible){Snap(Goal);return;}
            Value=from+(Goal-from)*Ease((float)Math.Max(0,t));
            Paint();
        }
    }
    // A short mouse click should still be visible if down and up fit in one frame.
    sealed class Touch {
        readonly Tween[] levels;
        public int Hot{get;private set;}
        public int Down{get;private set;}
        public Touch(MemoryTray app,Control view,int count){
            Hot=Down=-1;
            levels=new Tween[count];
            for(int i=0;i<count;i++)levels[i]=new Tween(app,view);
        }
        public float this[int i]{get{return levels[i].Value;}}
        public void Move(int i){
            if(i==Hot)return;
            if(Hot>=0)levels[Hot].To(0,120);
            Hot=i;
            if(i>=0)levels[i].To(i==Down?1:.43f,90,.14f);
        }
        public void Press(int i){
            Move(i);Down=i;
            if(i>=0)levels[i].To(1,60,.68f);
        }
        public void Release(){
            if(Down>=0)levels[Down].To(Down==Hot?.43f:0,145);
            Down=-1;
        }
        public void Clear(){
            Hot=Down=-1;
            foreach(var level in levels)if(level.Active||level.Value!=0)level.Snap(0);
        }
    }
    static float Push(float level){return Math.Max(0,(level-.43f)/.57f);}
    void Feedback(Graphics g,float amount,float x,float y,float w,float h,float r){
        if(amount<=0)return;
        float p=Push(amount),d=p*.85f;
        Color tint=Color.FromArgb((int)((Light?40:52)*amount),accent);
        Box(g,tint,x+d,y+d,w-2*d,h-2*d,r);
    }
    void FlyIn(){
        if(!Animate){previewFade.Snap(1);fly.Show(panel);return;}
        previewFade.Snap(.18f);fly.Show(panel);previewFade.To(1,135);
    }
    void FlyAway(){
        if(!fly.Visible){CancelPointer();return;}
        previewFade.To(0,110);
    }
    void TurnPage(){
        extraPage=!extraPage;
        turn.To(extraPage?1:0,165);
    }
    bool SecondPage{get{return turn.Active?turn.Value>=.5f:extraPage;}}

    Rectangle firstBounds,lastBounds;
    int oldRadius;
    bool expandingRows;
    Bitmap beforeMode,afterMode;
    static void SetPanelBounds(Widget view,Rectangle bounds,int radius){
        view.Bounds=bounds;
        using(var shape=PathRound(0,0,bounds.Width,bounds.Height,radius)){
            var old=view.Region;view.Region=new Region(shape);if(old!=null)old.Dispose();
        }
        view.Invalidate();
    }
    Bitmap ModeImage(){
        var image=new Bitmap(U(W),U(H),PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(image)){g.Clear(surface);PaintWidget(g,scale);}
        return image;
    }
    void BeginResize(View next){
        if(!Animate||!panel.Visible||folded||hidden||Docked||next==opt.模式)return;
        firstBounds=panel.Bounds;oldRadius=U(CornerRadius);
        expandingRows=(opt.模式==View.日常||opt.模式==View.详细)&&(next==View.日常||next==View.详细);
        if(!expandingRows)beforeMode=ModeImage();
    }
    void PlacePanel(Rectangle target){
        if(beforeMode==null&&!expandingRows){SetPanelBounds(panel,target,U(CornerRadius));return;}
        lastBounds=target;
        if(!expandingRows)afterMode=ModeImage();
        int duration=expandingRows?Math.Max(80,185*Math.Abs(firstBounds.Height-target.Height)/Math.Max(1,U(44))):185;
        resize.Snap(0);resize.To(1,duration);
    }
    void ReleaseImages(){
        if(beforeMode!=null)beforeMode.Dispose();
        if(afterMode!=null)afterMode.Dispose();
        beforeMode=afterMode=null;expandingRows=false;
    }
    void FinishResize(){if(resize.Active)resize.Snap(1);}
    void ResizeFrame(float t){
        var a=firstBounds;var b=lastBounds;
        var r=Rectangle.FromLTRB(Lerp(a.Left,b.Left,t),Lerp(a.Top,b.Top,t),
            Lerp(a.Right,b.Right,t),Lerp(a.Bottom,b.Bottom,t));
        SetPanelBounds(panel,r,Lerp(oldRadius,U(CornerRadius),t));
        if(t>=1)ReleaseImages();
    }
    // Keep native text at 1:1 pixels, even while the window is changing shape.
    void DrawModeImage(Graphics g,Bitmap image,float alpha){
        if(alpha<=0)return;
        var area=new Rectangle((panel.Width-image.Width)/2,(panel.Height-image.Height)/2,image.Width,image.Height);
        using(var attributes=new ImageAttributes()){
            var matrix=new ColorMatrix{Matrix33=alpha};
            attributes.SetColorMatrix(matrix);
            g.DrawImage(image,area,0,0,image.Width,image.Height,GraphicsUnit.Pixel,attributes);
        }
    }
    void DrawResize(Graphics g){
        if(expandingRows){
            PaintWidget(g,scale,panel.Height/scale);
            return;
        }
        float t=resize.Value;
        g.Clear(surface);
        DrawModeImage(g,beforeMode,Math.Max(0,1-2.1f*t));
        DrawModeImage(g,afterMode,Math.Max(0,1.6f*t-.6f));
    }

    void CheckMotion(){
        var prefs=json.Serialize(opt);
        exerciseMotion=true;
        try{
            opt.模式=View.日常;opt.常驻位置=Corner.左上角;LayoutPanel();panel.Show();
            using(var sw=new Switch(this){on=green,off=sub,Size=new Size(60,32)}){
                panel.Controls.Add(sw);sw.Checked=true;Advance(Now+.075);
                using(var snap=new Bitmap(60,32)){
                    sw.DrawToBitmap(snap,sw.ClientRectangle);
                    if(snap.GetPixel(30,16).R<235||snap.GetPixel(50,16).R>230)
                        throw new Exception("Toggle did not pass through center");
                }
                panel.Controls.Remove(sw);
            }
            Advance(Now+.3);
            var a=panel.Bounds;
            panelTouch.Press(1);panelTouch.Release();
            if(panelTouch[1]<.5f)throw new Exception("Fast tap lost");
            Advance(Now+.3);
            if(frames.Enabled||Math.Abs(panelTouch[1]-.43f)>.001f)throw new Exception("Tap did not settle");
            ChangeMode(View.详细);
            if(!resize.Active)throw new Exception("Resize did not start");
            Advance(Now+.088);
            if(a.Location!=panel.Location||panel.Height<=a.Height||panel.Height>=U(H))throw new Exception("Resize midpoint");
            var midway=panel.Bounds;
            ChangeMode(View.日常);
            if(panel.Bounds!=midway)throw new Exception("Resize reversed with a jump");
            Advance(Now+.4);
            if(panel.Bounds!=a||resize.Active)throw new Exception("Reverse resize");
            ChangeMode(View.详细);Advance(Now+.4);
            TurnPage();Advance(Now+.05);TurnPage();Advance(Now+.3);
            if(turn.Active||SecondPage||panel.Height!=U(130))throw new Exception("Reverse page");
            foreach(View mode in new[]{View.极简,View.迷你,View.胶囊,View.日常}){
                ChangeMode(mode);Advance(Now+.08);
                using(var image=new Bitmap(panel.Width,panel.Height))
                using(var g=Graphics.FromImage(image))DrawResize(g);
                Advance(Now+.4);
                if(panel.Size!=new Size(U(W),U(H))||beforeMode!=null||afterMode!=null||frames.Enabled)
                    throw new Exception("Mode transition did not settle");
            }
            ChangeMode(View.胶囊);Advance(Now+.4);
            if(Hit(new Point(U(16),U(15)))!=5||Hit(new Point(U(95),U(15)))!=3)throw new Exception("Capsule hit area");
            opt.隐私=true;
            if(ActionIndex(3)!=-1||FlyHit(new Point(U(60),U(90)))!=-1)throw new Exception("Redacted targets");
            opt.隐私=false;
            fly.Bounds=new Rectangle(-30000,-30000,U(flyW),U(flyH));
            FlyIn();Advance(Now+.06);
            if(!fly.Visible||fly.Opacity<=.18||fly.Opacity>=1)throw new Exception("Preview fade in");
            FlyAway();Advance(Now+.04);previewFade.To(1,90);Advance(Now+.2);
            if(!fly.Visible||fly.Opacity!=1)throw new Exception("Preview fade cancelled");
            FlyAway();Advance(Now+.2);
            if(fly.Visible||frames.Enabled)throw new Exception("Preview did not hide");
            Trace("Toggle midpoint and preview fade reversal verified");
            opt.交互动效=MotionChoice.关闭;
            ChangeMode(View.详细);TurnPage();
            if(resize.Active||turn.Active||frames.Enabled||!SecondPage)throw new Exception("Motion off");
            opt.交互动效=MotionChoice.跟随系统;
            Trace("Follow Windows animations = "+Animate);
            Trace("Press, resize, reverse, all modes, page, motion off and timer idle verified");
        }finally{
            FinishAnimations();panel.Hide();exerciseMotion=false;extraPage=false;turn.Snap(0);
            opt=json.Deserialize<Options>(prefs);LayoutPanel();
        }
    }
}
