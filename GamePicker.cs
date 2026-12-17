using System;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;

partial class MemoryTray {
    string GameButtonText(){return (library.Auto?"自动  ·  ":"")+selectedGame.Title;}
    sealed class GameSearch:TextBox {
        public Color HintColor;
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            // Native edit controls draw their cue in system gray, even on a dark background.
            bool paint=m.Msg==0x000f,print=m.Msg==0x0318||m.Msg==0x0317;
            if((!paint&&!print)||!IsHandleCreated||TextLength!=0||print&&m.WParam==IntPtr.Zero)return;
            using(var g=paint?CreateGraphics():Graphics.FromHdc(m.WParam)){
                TextRenderer.DrawText(g,"搜索游戏或缩写，如 CS2、LOL",Font,new Rectangle(3,0,Width-3,Height),HintColor,
                    TextFormatFlags.SingleLine|TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
        }
    }
    async Task PickGame(Form owner,Action<Game> choose){
        Game picked=null;
        bool confirmed=false;
        using(var f=Sheet("选择游戏","每款游戏单独保存清理清单和最近三次内存峰值。",438,504)){
            f.StartPosition=FormStartPosition.CenterParent;
            var search=new GameSearch{HintColor=sub,BorderStyle=BorderStyle.None,BackColor=raised,ForeColor=fg,
                Font=Face(U(14)),AccessibleName="搜索游戏名称或缩写",MaxLength=48};
            Position(f,search,57,97,300,24);
            var clear=QuietButton(f,"清空",361,88,55,()=>{search.Clear();search.Focus();});
            clear.ForeColor=sub;
            var rows=Rows(f,181,394,252,42);
            rows.AccessibleName="游戏列表，按回车选择";
            var detected=RunningGame();
            var auto=ActionButton(f,"自动识别",22,135,108,()=>{confirmed=true;f.Close();});
            auto.ForeColor=library.Auto?accent:fg;
            string autoLabel=detected==null?"未检测到游戏，沿用上次选择":"检测到 "+detected.Title;
            var apply=ActionButton(f,"选用游戏",306,450,110,()=>{},true);
            Action select=()=>{
                var game=rows.SelectedItem as Game;
                if(game==null)return;
                picked=game;confirmed=true;f.Close();
            };
            apply.Click+=(s,e)=>select();
            Action filter=()=>{
                clear.Visible=search.TextLength>0;
                var matches=games.Where(g=>g.Matches(search.Text)).OrderByDescending(g=>sessions[g.Id].Bytes>0)
                    .ThenByDescending(g=>g==selectedGame).ToArray();
                rows.BeginUpdate();rows.Items.Clear();rows.Items.AddRange(matches);
                if(matches.Length>0)rows.SelectedIndex=0;
                else rows.Items.Add("没有匹配的游戏，试试中文名或英文缩写");
                rows.EndUpdate();
                apply.Enabled=matches.Length>0;
                apply.BackColor=apply.Enabled?accent:raised;
                apply.ForeColor=apply.Enabled?primaryInk:sub;
                f.Invalidate();
            };
            search.GotFocus+=(s,e)=>f.Invalidate();
            search.LostFocus+=(s,e)=>f.Invalidate();
            search.TextChanged+=(s,e)=>filter();
            search.KeyDown+=(s,e)=>{
                if(e.KeyCode==Keys.Down){rows.Focus();e.SuppressKeyPress=true;}
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;select();}
            };
            rows.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;select();}};
            rows.DoubleClick+=(s,e)=>select();
            f.Paint+=(s,e)=>{
                var g=e.Graphics;
                Box(g,raised,22,88,337,36,9);
                if(search.Focused)using(var focus=new Pen(Mix(sub,accent,.5f),1))using(var shape=PathRound(22,88,337,36,9))g.DrawPath(focus,shape);
                using(var pen=new Pen(sub,1.5f))g.DrawEllipse(pen,35,99,11,11);
                Line(g,sub,44.5f,108.5f,49,113,1.5f);
                T(g,autoLabel,141,153,274,12,sub,false,1);
                T(g,"当前  "+selectedGame.Title,24,468,267,13,sub);
            };
            rows.DrawItem+=(s,e)=>{
                if(e.Index<0||e.Index>=rows.Items.Count)return;
                var g=e.Graphics;var st=g.Save();g.TranslateTransform(0,e.Bounds.Y);Prepare(g,scale);
                bool on=(e.State&DrawItemState.Selected)!=0;
                var game=rows.Items[e.Index] as Game;
                if(game==null)T(g,rows.Items[e.Index].ToString(),14,21,357,13,sub);
                else{
                    var live=sessions[game.Id].Bytes;
                    T(g,game.Title,15,21,180,13.5f,on?accent:fg,on);
                    T(g,game.Category,198,21,66,12,sub);
                    string label=live>0?MB(live):game==selectedGame?"当前":game.Id.ToUpperInvariant();
                    T(g,label,262,21,98,12,live>0||game==selectedGame?accent:sub,false,1);
                }
                g.Restore(st);
            };
            f.ActiveControl=search;
            filter();
            if(test){
                PreviewSheet(f,"games");search.Text="LOL";PreviewSheet(f,"games-search");
                if(!apply.Enabled||rows.Items.Count!=1)throw new Exception("Search result");
                search.Text="zzzz-empty";PreviewSheet(f,"games-empty");
                if(apply.Enabled)throw new Exception("Empty game selection");
            }
            else await OpenSheet(f,"games",owner);
        }
        if(confirmed&&!owner.IsDisposed)choose(picked);
    }
}
