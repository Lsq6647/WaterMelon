using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Windows.Forms;

public class Drink { public DateTime Time {get;set;} public int Ml {get;set;} }
public class Rule {
    public string Name {get;set;}
    public int Start {get;set;}
    public int End {get;set;}
    public int Every {get;set;}
    public int Days {get;set;}
    public bool Enabled {get;set;}
    public DateTime? Last {get;set;}
}
public class Data {
    public int Goal {get;set;}
    public int DefaultMl {get;set;}
    public List<Drink> Drinks {get;set;}
    public List<Rule> Rules {get;set;}
    public Data() { Goal=1800; Drinks=new List<Drink>(); Rules=new List<Rule>(); }
}
class Tracker : ApplicationContext {
    static readonly Color Blue=Color.FromArgb(0,105,190), Ink=Color.FromArgb(21,42,65);
    static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WaterTracker");
    static readonly string FilePath=Path.Combine(Folder,"data.json");
    readonly Data data;
    readonly Form desk, card, popup, reminder;
    readonly NotifyIcon tray;
    readonly Panel[] pages=new Panel[4];
    readonly SmoothButton[] navigation=new SmoothButton[4];
    readonly Panel charts;
    readonly StatisticsSummary statisticsSummary;
    readonly Action refreshRules;
    readonly Icon appIcon;
    readonly System.Windows.Forms.Timer timer;
    readonly Label total, count, cardCount, cardAmount, popupTotal;
    readonly ProgressRing ring, smallRing;
    readonly ListBox records;
    readonly Trend trend;
    int period=1, metric;
    DateTime statisticsDate=DateTime.Today;
    readonly Button dateButton;
    readonly Label remaining, reminderText;
    readonly ListBox recent;
    readonly Label emptyRecords, emptyRecent;
    readonly ProgressRing popupRing;
    readonly List<Button> defaultButtons=new List<Button>();
    DateTime renderedDay;
    bool exiting;
    static readonly DataContractJsonSerializer Serializer=new DataContractJsonSerializer(typeof(Data));

    [STAThread] static void Main(string[] args) {
        if(args.Contains("--self-test")) { SelfTest(); return; }
        if(args.Length==2 && args[0]=="--render-ui") {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using(var preview=new Tracker(args[1])) {}
            return;
        }
        bool first;
        using(var mutex=new Mutex(true,@"Local\WaterTracker.Desktop",out first)) {
            if(!first) { MessageBox.Show("喝水记录已运行，请查看右下角托盘。"); return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new Tracker()); }
            catch(Exception e) { MessageBox.Show(e.Message,"WaterMelon"); Environment.ExitCode=1; }
        }
    }
    static void SelfTest() {
        var now=new DateTime(2026,12,1,10,0,0);
        var rule=new Rule {Start=540, End=1080, Every=60, Days=31, Enabled=true};
        if(!Due(rule,now) || Due(rule,now.AddMinutes(1)) || Due(rule,now.AddDays(4))) Environment.Exit(1);
        rule.Last=now;
        if(Due(rule,now)) Environment.Exit(1);
        using(var stream=new MemoryStream()) {
            var data=new Data {DefaultMl=300}; data.Drinks.Add(new Drink{Time=now,Ml=250}); data.Rules.Add(rule);
            data.Rules.Add(new Rule {Name="New reminder", Start=540, Days=31, Enabled=true});
            Serializer.WriteObject(stream,data); stream.Position=0;
            var copy=(Data)Serializer.ReadObject(stream);
            if(copy.Drinks.Single().Ml!=250 || copy.Rules[0].Last!=now || copy.Rules[1].Last.HasValue || copy.Goal!=1800 || copy.DefaultMl!=300) Environment.Exit(1);
        }
    }
    static Data Load() {
        if(!File.Exists(FilePath)) return new Data();
        using(var stream=File.OpenRead(FilePath)) return (Data)Serializer.ReadObject(stream);
    }
    void Save() {
        Directory.CreateDirectory(Folder);
        var temporary=FilePath+".tmp";
        using(var stream=File.Create(temporary)) { Serializer.WriteObject(stream,data); stream.Flush(true); }
        if(File.Exists(FilePath)) File.Replace(temporary,FilePath,null);
        else File.Move(temporary,FilePath);
    }
    bool Commit(Action undo) {
        try { Save(); return true; }
        catch(Exception e) { undo(); MessageBox.Show(e.Message,"无法保存记录"); return false; }
    }
    Tracker(string preview=null) {
        data=preview==null?Load():new Data();
        if(preview!=null) {
            data.Rules.Add(new Rule{Name="工作日喝水",Start=480,End=1080,Every=60,Days=31,Enabled=true});
            data.Rules.Add(new Rule{Name="周末上午",Start=600,End=600,Days=96,Enabled=false});
            var today=DateTime.Today;
            for(int i=6;i>0;i--) data.Drinks.Add(new Drink{Time=today.AddDays(-i),Ml=new[]{0,1350,1620,1450,1180,1310,1100}[i]});
            foreach(int ml in new[]{200,150,250,250}) data.Drinks.Add(new Drink{Time=today.AddHours(7+data.Drinks.Count-6),Ml=ml});
        }
        if(data.DefaultMl<=0) data.DefaultMl=300;
        appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        desk=Window("WaterMelon", 980, 606, Color.FromArgb(247,249,252));
        desk.StartPosition=FormStartPosition.CenterScreen;
        desk.ShowInTaskbar=true;
        desk.MaximizeBox=true;
        card=Window("WaterMelon",284,605,Color.FromArgb(229,246,255));
        card.TopMost=true;
        card.Opacity=.98;
        popup=Window("WaterMelon",332,280,Color.FromArgb(43,68,90));
        popup.FormBorderStyle=FormBorderStyle.None;
        using(var outline=Round(new Rectangle(0,0,popup.Width,popup.Height),15)) popup.Region=new Region(outline);
        popup.TopMost=true;
        popup.Deactivate+=(s,e)=>popup.Hide();

        var nav=Surface(desk,0,0,137,606,Color.FromArgb(239,244,250),0);
        Put(nav,Label("WaterMelon",12,Ink),18,16,110,31);
        var labels=new[]{"今日","统计","提醒","设置"};
        for(int i=0;i<labels.Length;i++) {
            int page=i;
            var item=(SmoothButton)Button(labels[i],()=>Navigate(page));
            item.Navigation=true;
            item.Sidebar=true; item.NavIcon=page;
            item.Font=new Font("Microsoft YaHei UI",12,FontStyle.Bold);
            navigation[i]=item;
            Put(nav,item,10,61+i*46,117,39);
        }
        Put(nav,Button("悬浮卡片",()=>Show(card)),12,549,113,37);
        for(int i=0;i<pages.Length;i++) {
            pages[i]=Surface(desk,137,0,843,606,desk.BackColor,0);
            pages[i].Visible=false;
        }
        var todayPage=pages[0];
        Put(todayPage,Label("今日喝水",23,Ink),19,16,290,43);
        var overview=Surface(todayPage,19,75,390,150,Color.FromArgb(252,253,255),16);
        smallRing=new ProgressRing(); Put(overview,smallRing,12,18,111,111);
        total=Label("",18,Ink); Put(overview,total,132,35,250,46);
        count=Label("",10,Muted); Put(overview,count,135,83,237,28);
        Put(todayPage,Label("快速记录喝水",13,Ink),20,235,250,32);
        Quick(todayPage,19,275,78,false);
        var history=Surface(todayPage,19,330,390,252,Color.FromArgb(252,253,255),16);
        Put(history,Label("今日记录",13,Ink),14,9,145,32);
        Put(history,Button("删除所选",DeleteDrink),281,10,96,30);
        records=StyledList(history.BackColor,43,DrawDrink);
        Put(history,records,12,48,366,192);
        emptyRecords=Label("今天还没有记录，喝一杯再来记下吧。",10,Muted);
        Put(history,emptyRecords,20,60,340,45);
        charts=Surface(todayPage,425,75,399,507,Color.FromArgb(252,253,255),16);
        Put(charts,Label("饮水趋势",17,Ink),14,8,190,38);
        Segments(charts,15,53,32,new[]{"日","周","月","年"},period,index=>{period=index;RefreshTrend();});
        Segments(charts,153,53,45,new[]{"水量","次数"},metric,index=>{metric=index;RefreshTrend();});
        dateButton=Button(statisticsDate.ToString("yyyy-MM-dd")+"  ▾",()=>OpenCalendar());
        Put(charts,dateButton,254,53,130,32);
        trend=new Trend(); Put(charts,trend,10,101,377,301);
        statisticsSummary=new StatisticsSummary();
        Put(charts,statisticsSummary,13,416,373,75);
        Put(pages[1],Label("饮水统计",23,Ink),19,16,290,43);
        Put(pages[2],Label("喝水提醒",23,Ink),19,16,290,43);
        var rulePanel=Surface(pages[2],19,75,804,507,Color.White,16);
        refreshRules=BuildRules(rulePanel);
        Put(pages[3],Label("设置",23,Ink),19,16,290,43);
        BuildSettings(Surface(pages[3],19,75,804,265,Color.White,16));
        Navigate(0);

        ring=new ProgressRing(); Put(card,ring,37,19,210,210);
        cardAmount=Label("",22,Ink);
        cardAmount.Font=new Font("Segoe UI Semibold",22);
        cardAmount.TextAlign=ContentAlignment.MiddleCenter;
        Put(card,cardAmount,11,223,262,41);
        cardCount=Label("",9,Muted);
        cardCount.TextAlign=ContentAlignment.MiddleCenter;
        Put(card,cardCount,11,264,262,23);
        Quick(card,11,291,53,false);
        var latest=Surface(card,11,344,262,190,Color.FromArgb(240,250,255),13);
        var recentTitle=Label("最近记录",11,Ink);
        recentTitle.Font=new Font("Microsoft YaHei UI",11,FontStyle.Bold);
        Put(latest,recentTitle,14,5,127,34);
        var more=new LinkLabel{Text="全部记录  ›",LinkColor=Blue,ActiveLinkColor=Ink,VisitedLinkColor=Blue,
            LinkBehavior=LinkBehavior.HoverUnderline,Font=new Font("Microsoft YaHei UI",9),
            TextAlign=ContentAlignment.MiddleRight,BackColor=Color.Transparent};
        more.LinkClicked+=(sender,args)=>OpenPage(0);
        Put(latest,more,158,6,89,32);
        recent=StyledList(latest.BackColor,34,(e,item)=>DrawRecentDrink(e,((RecordRow)item).Drink,recent.Items.Count));
        recent.SelectionMode=SelectionMode.None;
        Put(latest,recent,8,41,246,138);
        emptyRecent=Label("今天还没有饮水记录",9,Muted);
        Put(latest,emptyRecent,16,52,222,39);
        var tabs=Surface(card,11,547,262,45,Color.FromArgb(242,251,255),12);
        Put(tabs,Button("◉ 今日",()=>Show(card)),5,4,79,36);
        Put(tabs,Button("▥ 统计",()=>OpenPage(1)),91,4,79,36);
        Put(tabs,Button("♧ 提醒",EditRules),177,4,79,36);

        Put(popup,Label("WaterMelon",11,Color.White),13,7,210,34);
        Put(popup,Button("×",()=>popup.Hide(),true),285,8,33,30);
        popupRing=new ProgressRing(true); Put(popup,popupRing,12,48,89,89);
        popupTotal=Label("",14,Color.White); Put(popup,popupTotal,114,51,209,65);
        remaining=Label("",9,Color.FromArgb(205,231,249));
        Put(popup,remaining,115,112,200,26);
        Quick(popup,12,153,62,true);
        Put(popup,Button("▥ 查看统计",()=>OpenPage(1),true),12,215,147,38);
        Put(popup,Button("♧ 提醒设置",()=>{popup.Hide();EditRules();},true),172,215,147,38);
        reminder=new ReminderWindow();
        reminderText=Label("",11,Color.White);
        Put(reminder,Label("该喝水了",16,Color.White),16,10,270,35);
        Put(reminder,reminderText,17,47,278,51);
        Put(reminder,Button("关闭",()=>reminder.Hide(),true),216,105,78,30);
        if(preview!=null) {
            RefreshViews();
            Directory.CreateDirectory(preview);
            foreach(var surface in new[]{desk,card,popup}) {
                surface.Show();
                if(surface==desk) {
                    for(int page=0;page<pages.Length;page++) {
                        navigation[page].PerformClick();
                        if(!pages[page].Visible || !navigation[page].Selected || pages.Count(item=>item.Visible)!=1)
                            throw new InvalidOperationException("Navigation failed.");
                    }
                    Navigate(1);
                    var previousDate=statisticsDate;
                    for(int attempt=1;attempt<=2;attempt++) {
                        var selectedDate=attempt==1?new DateTime(2026,8,31):previousDate.AddDays(-2);
                        OpenCalendar(selectedDate);
                        if(statisticsDate!=selectedDate||!dateButton.Text.StartsWith(selectedDate.ToString("yyyy-MM-dd")))
                            throw new InvalidOperationException("Calendar selection did not update.");
                    }
                    OpenCalendar(previousDate);
                    ShowDrinkEditor(preview);
                    var edited=RuleDialog(desk,new Rule{Name="工作日喝水",Start=480,End=1020,Every=60,Days=31,Enabled=true},preview);
                    if(edited==null||edited.Start!=480||edited.Every!=60||edited.Days!=31)throw new InvalidOperationException("Reminder editor did not save.");
                    Navigate(3);
                    using(var image=new Bitmap(desk.Width,desk.Height)) {
                        desk.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                        image.Save(Path.Combine(preview,"Settings.png"));
                    }
                    Navigate(0);
                }
                Application.DoEvents();
                using(var render=new Bitmap(surface.Width,surface.Height)) {
                    surface.DrawToBitmap(render,new Rectangle(0,0,render.Width,render.Height));
                    render.Save(Path.Combine(preview,surface==desk?"Dashboard.png":surface==card?"Card.png":"Tray.png"));
                }
                surface.Dispose();
            }
            using(var menuPreview=CreateTrayMenu()) {
                menuPreview.Show(new Point(40,40));
                Application.DoEvents();
                menuPreview.Items[0].Select();
                using(var render=new Bitmap(menuPreview.Width,menuPreview.Height)) {
                    menuPreview.DrawToBitmap(render,new Rectangle(Point.Empty,render.Size));
                    render.Save(Path.Combine(preview,"TrayMenu.png"));
                }
                menuPreview.Close();
            }
            ShowReminder("工作日提醒");
            Application.DoEvents();
            if(!reminder.Visible) throw new InvalidOperationException("Reminder did not show.");
            using(var other=new Form()) {
                other.Show(); other.Activate(); Application.DoEvents();
                if(!reminder.Visible) throw new InvalidOperationException("Reminder closed when focus changed.");
                ShowReminder("下一次提醒");
                if(!reminder.Visible || reminderText.Text!="下一次提醒")
                    throw new InvalidOperationException("Reminder did not update.");
            }
            reminder.Controls.OfType<Button>().Single().PerformClick();
            if(reminder.Visible) throw new InvalidOperationException("Close did not hide reminder.");
            reminder.Dispose();
            return;
        }
        var menu=CreateTrayMenu();
        tray=new NotifyIcon{Icon=desk.Icon,Text="WaterMelon",Visible=true,ContextMenuStrip=menu};
        tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left) { if(popup.Visible) popup.Hide(); else ShowPopup(); }};
        timer=new System.Windows.Forms.Timer{Interval=1000};
        timer.Tick+=(s,e)=>Tick();
        RefreshViews();
        desk.Show();
        var area=Screen.FromControl(desk).WorkingArea;
        card.Location=new Point(area.Right-card.Width-20,area.Top+35);
        card.Show();
        timer.Start();
    }
    Form Window(string title,int w,int h,Color background) {
        var form=new Form{Text=title,ClientSize=new Size(w,h),BackColor=background,
            FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false,ShowInTaskbar=false,Icon=appIcon,
            StartPosition=FormStartPosition.Manual,AutoScaleMode=AutoScaleMode.Dpi,Font=new Font("Microsoft YaHei UI",10)};
        form.FormClosing+=(s,e)=>{ if(!exiting && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;form.Hide();} };
        form.Resize+=(s,e)=>{if(form.WindowState==FormWindowState.Minimized) form.Hide();};
        return form;
    }
    static void Show(Form form) { form.Show(); form.WindowState=FormWindowState.Normal; form.Activate(); }
    ContextMenuStrip CreateTrayMenu() {
        var menu=new ContextMenuStrip {
            Renderer=new TrayMenuRenderer(),Font=new Font("Microsoft YaHei UI",10),
            ShowImageMargin=true,ImageScalingSize=new Size(18,18),Padding=new Padding(6,7,6,7)
        };
        AddTrayItem(menu,"打开仪表盘",1,()=>Show(desk));
        AddTrayItem(menu,"打开悬浮卡片",0,()=>Show(card));
        AddTrayItem(menu,"提醒设置",2,EditRules);
        menu.Items.Add(new ToolStripSeparator{Margin=new Padding(5,3,5,3)});
        AddTrayItem(menu,"退出 WaterMelon",4,()=>desk.BeginInvoke(new Action(ExitThread)));
        return menu;
    }
    static void AddTrayItem(ContextMenuStrip menu,string text,int icon,Action action) {
        var color=icon==4?Color.FromArgb(155,67,80):Blue;
        var image=new Bitmap(18,18);
        using(var g=Graphics.FromImage(image)) {
            if(icon==4) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var pen=new Pen(color,1.5f)) {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    g.DrawArc(pen,3,3,12,12,-55,290);
                    g.DrawLine(pen,9,1,9,8);
                }
            } else DrawNavIcon(g,icon,0,0,color);
        }
        var item=new ToolStripMenuItem(text,image,(sender,e)=>action()) {
            AutoSize=false,Size=new Size(179,34),ForeColor=icon==4?color:Ink,
            Padding=new Padding(6,0,9,0)
        };
        menu.Items.Add(item);
        menu.Disposed+=(sender,e)=>image.Dispose();
    }
    class TrayMenuRenderer : ToolStripRenderer {
        static readonly Color Background=Color.FromArgb(248,251,255);
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
            e.Graphics.Clear(Background);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
            using(var pen=new Pen(Color.FromArgb(223,233,245)))
                e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
            if(e.Item.Selected) RowFill(e.Graphics,new Rectangle(2,1,e.Item.Width-4,e.Item.Height-2),Color.FromArgb(224,239,254),8);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
            using(var pen=new Pen(Color.FromArgb(223,233,245)))
                e.Graphics.DrawLine(pen,9,e.Item.Height/2,e.Item.Width-9,e.Item.Height/2);
        }
        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e) {
            if(e.Image!=null)e.Graphics.DrawImage(e.Image,new Rectangle(9,(e.Item.Height-18)/2,18,18));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            TextRenderer.DrawText(e.Graphics,e.Text,e.TextFont,new Rectangle(37,0,e.Item.Width-44,e.Item.Height),
                e.Item.ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
        }
    }
    void ShowPopup() {
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        int offset=reminder.Visible && Screen.FromControl(reminder).WorkingArea==area?reminder.Height+8:0;
        popup.Location=new Point(area.Right-popup.Width-12,area.Bottom-popup.Height-12-offset);
        Show(popup);
    }
    void ShowReminder(string message) {
        reminderText.Text=message;
        var area=Screen.PrimaryScreen.WorkingArea;
        reminder.Location=new Point(area.Right-reminder.Width-12,area.Bottom-reminder.Height-12);
        if(popup.Visible && popup.Bounds.IntersectsWith(reminder.Bounds))
            popup.Top=reminder.Top-popup.Height-8;
        if(!reminder.Visible) reminder.Show();
    }
    protected override void ExitThreadCore() {
        exiting=true;
        timer.Dispose(); tray.ContextMenuStrip.Dispose(); tray.Dispose(); popup.Dispose(); reminder.Dispose(); card.Dispose(); desk.Dispose();
        base.ExitThreadCore();
    }
    static void Put(Control parent,Control child,int x,int y,int w,int h) { child.SetBounds(x,y,w,h); parent.Controls.Add(child); }
    static Label Label(string text,int size,Color color) {return new Label{Text=text,ForeColor=color,Font=new Font(size>=17?"Microsoft YaHei UI":"Segoe UI",size,size>=17?FontStyle.Bold:FontStyle.Regular),TextAlign=ContentAlignment.MiddleLeft};}
    static GraphicsPath Round(Rectangle rect,int radius) {
        var path=new GraphicsPath();
        if(radius<=0){path.AddRectangle(rect);return path;}
        int d=radius*2;
        path.AddArc(rect.Left,rect.Top,d,d,180,90);path.AddArc(rect.Right-d,rect.Top,d,d,270,90);
        path.AddArc(rect.Right-d,rect.Bottom-d,d,d,0,90);path.AddArc(rect.Left,rect.Bottom-d,d,d,90,90);
        path.CloseFigure();return path;
    }
    static Panel Surface(Control parent,int x,int y,int w,int h,Color color,int radius) {
        var panel=radius>0?new GlassPanel(radius,color):new Panel{BackColor=color};
        Put(parent,panel,x,y,w,h);

        return panel;
    }
    class GlassPanel : Panel {
        readonly int radius;
        public GlassPanel(int radius,Color color) {this.radius=radius;BackColor=color;DoubleBuffered=true;}
        protected override void OnPaintBackground(PaintEventArgs e) {
            if(Width<3||Height<3)return;
            var g=e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var bounds=new Rectangle(0,0,Width-1,Height-1);
            using(var path=Round(bounds,radius))
            using(var tint=new LinearGradientBrush(bounds,ControlPaint.Light(BackColor,.38f),BackColor,65f))
            using(var rim=new Pen(Color.FromArgb(225,234,245))) {
                g.FillPath(tint,path);
                g.DrawPath(rim,path);
            }
        }
    }
    static Button Button(string text,Action action,bool dark=false) {
        var button=new SmoothButton(dark){Text=text,Cursor=Cursors.Hand,Font=new Font("Microsoft YaHei UI",9)};
        button.Click+=(s,e)=>action();
        return button;
    }
    class SmoothButton : Button {
        readonly bool dark;
        public bool Navigation, Selected, Sidebar;
        public int NavIcon;
        bool hover,pressed;
        public SmoothButton(bool dark) {
            this.dark=dark;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;pressed=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);pressed=false;Invalidate();}
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var rect=new Rectangle(1,1,Width-3,Height-3);
            if(rect.Width<4||rect.Height<4)return;
            Color top=dark?Color.FromArgb(78,111,137):Color.FromArgb(240,250,255);
            Color bottom=dark?Color.FromArgb(55,80,105):Color.FromArgb(211,236,253);
            if(Navigation) {
                top=bottom=Selected?Color.FromArgb(213,231,251):hover?Color.FromArgb(226,236,248):Parent.BackColor;
            }
            if(!Navigation&&(pressed||hover)){top=bottom;bottom=ControlPaint.Dark(bottom,pressed?.15f:.035f);}
            using(var shape=Round(rect,Math.Min(9,Math.Min(rect.Width,rect.Height)/2)))
            using(var fill=new LinearGradientBrush(rect,top,bottom,LinearGradientMode.Vertical))
            using(var edge=new Pen(dark?Color.FromArgb(99,129,152):Color.FromArgb(191,224,248))){
                g.FillPath(fill,shape);if(!Navigation)g.DrawPath(edge,shape);
            }
            if(Sidebar) DrawNavIcon(g,NavIcon,15,(Height-18)/2,Selected?Blue:Muted);
            var textBounds=Sidebar?new Rectangle(44,0,Width-48,Height):ClientRectangle;
            TextRenderer.DrawText(g,Text,Font,textBounds,dark?Color.White:Navigation&&!Selected?Ink:Blue,
                TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5));
        }
    }
    static void DrawNavIcon(Graphics g,int icon,int x,int y,Color color) {
        var saved=g.Save();
        g.TranslateTransform(x,y);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new Pen(color,1.55f)) {
            pen.StartCap=pen.EndCap=LineCap.Round;
            pen.LineJoin=LineJoin.Round;
            switch(icon) {
                case 0:
                    using(var drop=new GraphicsPath()) {
                        drop.AddBezier(9,1,7,5,3,8,3,12);
                        drop.AddBezier(3,12,3,19,15,19,15,12);
                        drop.AddBezier(15,12,15,8,11,5,9,1);
                        g.DrawPath(pen,drop);
                    }
                    break;
                case 1:
                    g.DrawLines(pen,new[]{new Point(2,3),new Point(2,16),new Point(17,16)});
                    g.DrawLines(pen,new[]{new Point(5,12),new Point(9,7),new Point(12,10),new Point(17,4)});
                    break;
                case 2:
                    using(var bell=new GraphicsPath()) {
                        bell.AddLines(new[]{new Point(3,13),new Point(5,10),new Point(5,7)});
                        bell.AddBezier(5,7,5,1,13,1,13,7);
                        bell.AddLines(new[]{new Point(13,7),new Point(13,10),new Point(15,13),new Point(3,13)});
                        g.DrawPath(pen,bell);
                    }
                    g.DrawArc(pen,7,13,4,4,22,136);
                    break;
                case 3:
                    for(int row=0;row<3;row++) {
                        int lineY=4+row*5, knob=row==1?12:6;
                        g.DrawLine(pen,2,lineY,knob-2,lineY);
                        g.DrawLine(pen,knob+2,lineY,16,lineY);
                        g.DrawEllipse(pen,knob-2,lineY-2,4,4);
                    }
                    break;
            }
        }
        g.Restore(saved);
    }
    static void Segments(Control parent,int x,int y,int width,string[] labels,int selected,Action<int> onChange) {
        var group=Surface(parent,x,y,width*labels.Length+4,32,Color.FromArgb(233,240,249),9);
        var items=new List<SmoothButton>();
        for(int i=0;i<labels.Length;i++) {
            int index=i;
            var item=(SmoothButton)Button(labels[i],()=>{
                foreach(var segment in items) { segment.Selected=false; segment.Invalidate(); }
                items[index].Selected=true;
                items[index].Invalidate();
                onChange(index);
            });
            item.Navigation=true;
            item.Selected=i==selected;
            items.Add(item);
            Put(group,item,2+i*width,2,width,28);
        }
    }
    void OpenCalendar(DateTime? previewSelection=null) {
        var selected=ChooseDate(desk,statisticsDate,"选择统计日期",previewSelection);
        if(!selected.HasValue)return;
        statisticsDate=selected.Value;
        dateButton.Text=statisticsDate.ToString("yyyy-MM-dd")+"  ▾";
        RefreshTrend();
    }
    DateTime? ChooseDate(Form owner,DateTime initial,string caption,DateTime? previewSelection=null) {
        using(var window=new Form{Text=caption,FormBorderStyle=FormBorderStyle.FixedDialog,
            StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,
            AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,ClientSize=new Size(343,358),
            BackColor=Color.FromArgb(248,251,255),Icon=appIcon}) {
            var selected=initial;
            var month=new DateTime(selected.Year,selected.Month,1);
            var title=Label("",15,Ink);
            title.TextAlign=ContentAlignment.MiddleCenter;
            Put(window,title,62,10,219,38);
            var cells=new SmoothButton[42];
            Action repaint=()=>{
                title.Text=month.ToString("yyyy 年 M 月");
                int lead=((int)month.DayOfWeek+6)%7;
                int days=DateTime.DaysInMonth(month.Year,month.Month);
                for(int i=0;i<cells.Length;i++) {
                    int day=i-lead+1;
                    cells[i].Visible=day>=1&&day<=days;
                    cells[i].Text=day.ToString();
                    cells[i].Selected=cells[i].Visible&&selected.Year==month.Year&&selected.Month==month.Month&&selected.Day==day;
                    cells[i].Invalidate();
                }
            };
            Put(window,Button("‹",()=>{if(month>new DateTime(1900,1,1)){month=month.AddMonths(-1);repaint();}}),13,12,44,33);
            Put(window,Button("›",()=>{if(month<new DateTime(9998,12,1)){month=month.AddMonths(1);repaint();}}),285,12,44,33);
            for(int i=0;i<7;i++) {
                var weekday=Label("一二三四五六日"[i].ToString(),10,Muted);
                weekday.TextAlign=ContentAlignment.MiddleCenter;
                Put(window,weekday,14+i*45,53,44,28);
            }
            for(int i=0;i<cells.Length;i++) {
                int index=i;
                var cell=(SmoothButton)Button("",()=>{
                    selected=month.AddDays(index-(((int)month.DayOfWeek+6)%7));
                    window.DialogResult=DialogResult.OK;
                });
                cell.Navigation=true;
                cell.Font=new Font("Segoe UI",11);
                cells[i]=cell;
                Put(window,cell,14+(i%7)*45,83+(i/7)*37,44,35);
            }
            Put(window,Button("今天",()=>{selected=DateTime.Today;window.DialogResult=DialogResult.OK;}),244,311,84,33);
            window.Shown+=(sender,eventArgs)=>{
                repaint();
                if(previewSelection.HasValue) window.BeginInvoke(new Action(()=>{
                    selected=previewSelection.Value;
                    month=new DateTime(selected.Year,selected.Month,1);
                    repaint();
                    int index=selected.Day-1+(((int)month.DayOfWeek+6)%7);
                    if(!cells[index].Visible||cells[index].Right>window.ClientSize.Width||cells[index].Bottom>window.ClientSize.Height)
                        throw new InvalidOperationException("Calendar cell is clipped.");
                    cells[index].PerformClick();
                }));
            };
            return window.ShowDialog(owner)==DialogResult.OK?(DateTime?)selected:null;
        }
    }
    void Quick(Control host,int x,int y,int w,bool dark) {
        Put(host,Button("+150",()=>AddDrink(150,DateTime.Now),dark),x,y,w-5,38);
        var standard=Button("",()=>AddDrink(data.DefaultMl,DateTime.Now),dark);
        defaultButtons.Add(standard);
        Put(host,Button("+250",()=>AddDrink(250,DateTime.Now),dark),x+w,y,w-4,38);
        Put(host,standard,x+2*w,y,w-4,38);
        Put(host,Button("+500",()=>AddDrink(500,DateTime.Now),dark),x+3*w,y,w-4,38);
        Put(host,Button("自定义",EditDrink,dark),x+4*w,y,w-4,38);
    }
    void AddDrink(int ml,DateTime timestamp) {
        var item=new Drink{Ml=ml,Time=timestamp}; data.Drinks.Add(item);
        if(Commit(()=>data.Drinks.Remove(item))) RefreshViews();
    }
    void DeleteDrink() {
        var row=records.SelectedItem as RecordRow;
        if(row==null) return;
        if(MessageBox.Show(desk,"删除这笔喝水记录？","WaterMelon",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
        data.Drinks.Remove(row.Drink);
        if(Commit(()=>data.Drinks.Add(row.Drink))) RefreshViews();
    }
    static Form Dialog(string title,int height) {
        return new Form{Text=title,ClientSize=new Size(425,height),StartPosition=FormStartPosition.CenterScreen,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,
            Font=new Font("Microsoft YaHei UI",10)};
    }
    void OpenPage(int page) {
        popup.Hide();
        Navigate(page);
        Show(desk);
    }
    void Navigate(int index) {
        for(int i=0;i<pages.Length;i++) {
            pages[i].Visible=i==index;
            navigation[i].Selected=i==index;
            navigation[i].Invalidate();
        }
        // The dashboard and statistics page share the same date, metric and trend.
        if(index==0 || index==1) {
            bool wide=index==1;
            charts.Parent=pages[index];
            charts.SetBounds(wide?19:425,75,wide?804:399,507);
            trend.Width=wide?780:377;
            statisticsSummary.Width=wide?777:373;
        }
        if(index==2) refreshRules();
    }
    void BuildSettings(Panel panel) {
        var goalRow=Surface(panel,16,15,772,70,Color.FromArgb(248,251,255),13);
        var cupRow=Surface(panel,16,95,772,70,Color.FromArgb(248,251,255),13);
        Put(goalRow,Label("◎",20,Blue),13,10,43,47);
        Put(cupRow,Label("♧",20,Blue),13,10,43,47);
        Put(goalRow,Label("每日目标",12,Ink),60,8,255,28);
        Put(goalRow,Label("决定今日进度环的目标水量",9,Muted),60,34,245,24);
        Put(cupRow,Label("常用杯量",12,Ink),60,8,255,28);
        Put(cupRow,Label("同步到仪表盘、悬浮卡片和托盘",9,Muted),60,34,245,24);
        var amount=SettingField(goalRow,data.Goal,570,12);
        var standard=SettingField(cupRow,data.DefaultMl,570,12);
        var status=Label("",10,Blue);
        Put(panel,status,153,194,240,36);
        var save=Button("保存设置",()=>{
            int goal=data.Goal, standardMl=data.DefaultMl;
            int newGoal,newStandard;
            if(!int.TryParse(amount.Text,out newGoal)||!int.TryParse(standard.Text,out newStandard)
                ||newGoal<1||newGoal>100000||newStandard<1||newStandard>100000) {
                status.Text="请输入 1–100,000 之间的整数";
                return;
            }
            data.Goal=newGoal; data.DefaultMl=newStandard;
            if(Commit(()=>{data.Goal=goal;data.DefaultMl=standardMl;})) {
                RefreshViews();status.Text="已保存";
            }
        });
        Put(panel,save,21,194,113,36);
        amount.TextChanged+=(s,e)=>status.Text="";
        standard.TextChanged+=(s,e)=>status.Text="";
    }
    static TextBox SettingField(Control panel,int value,int x,int y) {
        var background=Surface(panel,x,y,183,45,Color.FromArgb(236,242,249),11);
        var field=new TextBox{BorderStyle=BorderStyle.None,Text=value.ToString(),MaxLength=6,
            BackColor=background.BackColor,ForeColor=Ink,Font=new Font("Segoe UI Semibold",13)};
        Put(background,field,13,9,109,26);
        Put(background,Label("mL",10,Color.FromArgb(86,105,127)),131,7,41,31);
        return field;
    }
    void EditDrink() { ShowDrinkEditor(); }
    void ShowDrinkEditor(string preview=null) {
        popup.Hide();
        using(var form=Dialog("自定义记录",252)) {
            form.BackColor=Color.FromArgb(245,249,253);
            form.Icon=appIcon;
            Put(form,Label("自定义记录",18,Ink),18,8,280,38);
            var fields=Surface(form,17,55,391,124,Color.White,14);
            Put(fields,Label("水量",10,Muted),13,12,90,34);
            var amount=SettingField(fields,data.DefaultMl,119,7);
            Put(fields,Label("喝水时间",10,Muted),13,64,102,37);
            var day=DateTime.Today;
            Button date=null;
            date=Button(day.ToString("yyyy-MM-dd")+"  ▾",()=>{
                var selected=ChooseDate(form,day,"选择喝水日期");
                if(selected.HasValue) { day=selected.Value;date.Text=day.ToString("yyyy-MM-dd")+"  ▾"; }
            });
            Put(fields,date,119,65,141,38);
            var clock=Surface(fields,269,65,100,38,Color.FromArgb(236,242,249),10);
            var time=new TextBox{Text=DateTime.Now.ToString("HH:mm"),MaxLength=5,BorderStyle=BorderStyle.None,
                BackColor=clock.BackColor,ForeColor=Ink,Font=new Font("Segoe UI Semibold",12),TextAlign=HorizontalAlignment.Center};
            Put(clock,time,7,7,86,24);
            time.AccessibleName="喝水时间，小时和分钟";

            int ml=0,minutes=0;
            var status=Label("",9,Color.FromArgb(159,47,62));
            Put(form,status,18,184,385,21);
            var save=Button("保存记录",()=>{
                if(!int.TryParse(amount.Text,out ml)||ml<1||ml>100000) {status.Text="水量须为 1–100,000 mL。";amount.Focus();return;}
                if(!ParseClock(time.Text,out minutes)){status.Text="请输入有效时间，例如 08:30。";time.Focus();return;}
                form.DialogResult=DialogResult.OK;
            });
            var cancel=Button("取消",()=>form.DialogResult=DialogResult.Cancel);
            Put(form,cancel,211,208,85,34);
            Put(form,save,302,208,105,34);
            form.AcceptButton=save;
            form.CancelButton=cancel;
            form.ActiveControl=cancel;
            if(preview!=null) form.Shown+=(s,e)=>form.BeginInvoke(new Action(()=>{
                using(var render=new Bitmap(form.Width,form.Height)) {
                    form.DrawToBitmap(render,new Rectangle(Point.Empty,render.Size));
                    render.Save(Path.Combine(preview,"DrinkEditor.png"));
                }
                time.Text="25:00";
                save.PerformClick();
                if(status.Text.Length==0||form.DialogResult==DialogResult.OK)
                    throw new InvalidOperationException("Invalid drink time was accepted.");
                cancel.PerformClick();
            }));
            if(form.ShowDialog()==DialogResult.OK) AddDrink(ml,day.AddMinutes(minutes));
        }
    }
    void RefreshViews() {
        renderedDay=DateTime.Today;
        var today=data.Drinks.Where(x=>x.Time.Date==renderedDay).OrderByDescending(x=>x.Time).ToList();
        long ml=today.Sum(x=>(long)x.Ml);
        var percent=100.0*ml/data.Goal;
        string liters=string.Format("{0:N0} / {1:N0} mL",ml,data.Goal);
        string times="今日 "+today.Count+" 次";
        total.Text=liters; count.Text=times+"   ·   剩余 "+Math.Max(0,data.Goal-ml).ToString("N0")+" mL";
        cardAmount.Text=ml.ToString("N0")+" mL";
        cardCount.Text="目标 "+data.Goal.ToString("N0")+" mL    ·    "+times;
        popupTotal.Text=liters+"\n"+times;
        remaining.Text="剩余 "+Math.Max(0,data.Goal-ml).ToString("N0")+" mL";
        foreach(var button in defaultButtons)button.Text="+"+data.DefaultMl;
        recent.Items.Clear();
        foreach(var drink in today.Take(4)) recent.Items.Add(new RecordRow{Drink=drink});
        emptyRecords.Visible=emptyRecent.Visible=today.Count==0;
        records.Visible=recent.Visible=today.Count>0;
        popupRing.Percent=smallRing.Percent=ring.Percent=percent;
        popupRing.Invalidate();smallRing.Invalidate();ring.Invalidate();
        records.BeginUpdate(); records.Items.Clear();
        foreach(var drink in today) records.Items.Add(new RecordRow{Drink=drink});
        records.EndUpdate();
        RefreshTrend();
    }
    void RefreshTrend() {
        var day=statisticsDate;
        int index=period;
        DateTime begin=day, end=day.AddDays(1);
        if(index==1) {begin=day.AddDays(-6);end=day.AddDays(1);}
        if(index==2) {begin=new DateTime(day.Year,day.Month,1);end=begin.AddMonths(1);}
        if(index==3) {begin=new DateTime(day.Year,1,1);end=begin.AddYears(1);}
        var rows=data.Drinks.Where(x=>x.Time>=begin&&x.Time<end).ToList();
        var labels=new List<string>(); var values=new List<long>();
        for(var cursor=begin;cursor<end;) {
            var next=index==0?cursor.AddHours(1):index==3?cursor.AddMonths(1):cursor.AddDays(1);
            var bucket=rows.Where(x=>x.Time>=cursor&&x.Time<next);
            labels.Add(cursor.ToString(index==0?"HH时":index==3?"M月":"M/d"));
            values.Add(metric==0?bucket.Sum(x=>(long)x.Ml):bucket.LongCount());
            cursor=next;
        }
        trend.Target=metric==0 && (index==1||index==2)?data.Goal:0; trend.Values=values.ToArray(); trend.Labels=labels.ToArray(); trend.Invalidate();
        statisticsSummary.UpdateValues(begin,end.AddDays(-1),rows.Sum(x=>(long)x.Ml),rows.Count);
    }
    void EditRules() { OpenPage(2); }
    Action BuildRules(Panel panel) {
            var heading=Label("提醒计划",14,Ink);
            heading.Font=new Font("Microsoft YaHei UI",14,FontStyle.Bold);
            Put(panel,heading,19,14,220,34);
            var list=StyledList(panel.BackColor,74,DrawRule);
            Put(panel,list,16,65,772,421);
            var empty=Label("还没有提醒。添加一条规则，选择提醒时间和星期。",10,Muted);
            Put(panel,empty,23,74,620,44);
            Action refresh=()=>{
                var selected=list.SelectedItem;
                list.BeginUpdate();
                list.Items.Clear();
                foreach(var rule in data.Rules) list.Items.Add(rule);
                if(selected!=null && list.Items.Contains(selected)) list.SelectedItem=selected;
                list.EndUpdate();
                list.Visible=data.Rules.Count>0;
                empty.Visible=data.Rules.Count==0;
            };
            Action<bool> edit=add=>{
                int i=list.SelectedIndex; if(!add&&i<0)return;
                var original=add?new Rule{Name="喝水时间",Start=540,End=1080,Every=60,Days=31,Enabled=true}:data.Rules[i];
                var updated=RuleDialog(desk,original);
                if(updated==null)return;
                if(add) {data.Rules.Add(updated);Commit(()=>data.Rules.Remove(updated));}
                else {data.Rules[i]=updated;Commit(()=>data.Rules[i]=original);}
                refresh();
            };
            list.MouseClick+=(sender,e)=>{
                if(e.Button!=MouseButtons.Left)return;
                int item=list.IndexFromPoint(e.Location);
                if(item==ListBox.NoMatches||!list.GetItemRectangle(item).Contains(e.Location))return;
                list.SelectedIndex=item;
                edit(false);
            };
            list.KeyDown+=(sender,e)=>{
                if(e.KeyCode!=Keys.Enter||list.SelectedIndex<0)return;
                e.SuppressKeyPress=true;
                edit(false);
            };
            Put(panel,Button("新增提醒",()=>edit(true)),670,15,106,35);
            Put(panel,Button("编辑",()=>edit(false)),552,15,106,35);
            Put(panel,Button("删除",()=>{
                int i=list.SelectedIndex;if(i<0)return;
                if(MessageBox.Show(desk,"删除这条提醒？","喝水提醒",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                var original=data.Rules[i];data.Rules.RemoveAt(i);
                Commit(()=>data.Rules.Insert(i,original));refresh();
            }),434,15,106,35);
            return refresh;
    }
    static TextBox ReminderField(Control row,string value,int x,int width,int maxLength) {
        var background=Surface(row,x,34,width,39,Color.FromArgb(236,242,249),10);
        var field=new TextBox{Text=value,MaxLength=maxLength,BorderStyle=BorderStyle.None,
            BackColor=background.BackColor,ForeColor=Ink,Font=new Font("Microsoft YaHei UI",11)};
        Put(background,field,10,8,width-20,25);
        return field;
    }
    static bool ParseClock(string text,out int minutes) {
        DateTime time;
        bool valid=DateTime.TryParseExact(text.Trim(),new[]{"H:mm","HH:mm"},
            System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out time);
        minutes=valid?time.Hour*60+time.Minute:0;
        return valid;
    }
    static Rule RuleDialog(Form owner,Rule rule,string preview=null) {
        using(var form=Dialog("编辑提醒",440)) {
            form.ClientSize=new Size(466,440);
            form.BackColor=Color.FromArgb(245,249,253);
            form.StartPosition=FormStartPosition.CenterParent;
            form.Icon=owner.Icon;
            Put(form,Label("编辑提醒",19,Ink),20,9,280,39);
            bool enabled=rule.Enabled;
            var toggle=(SmoothButton)Button("",()=>{});
            Action refreshToggle=()=>{toggle.Text=enabled?"✓ 已启用":"已暂停";toggle.Selected=enabled;toggle.Invalidate();};
            toggle.Navigation=true;
            toggle.Click+=(s,e)=>{enabled=!enabled;refreshToggle();};
            refreshToggle();
            Put(form,toggle,342,13,105,32);

            var identity=Surface(form,18,56,430,86,Color.White,14);
            Put(identity,Label("提醒名称",10,Muted),13,6,190,26);
            var name=ReminderField(identity,rule.Name,13,404,40);

            var schedule=Surface(form,18,151,430,111,Color.White,14);
            Put(schedule,Label("开始时间",10,Muted),13,6,115,26);
            Put(schedule,Label("结束时间",10,Muted),150,6,115,26);
            Put(schedule,Label("间隔（分钟）",10,Muted),287,6,130,26);
            var start=ReminderField(schedule,TimeSpan.FromMinutes(rule.Start).ToString(@"hh\:mm"),13,125,5);
            var end=ReminderField(schedule,TimeSpan.FromMinutes(rule.End).ToString(@"hh\:mm"),150,125,5);
            var interval=ReminderField(schedule,rule.Every.ToString(),287,130,4);
            Put(schedule,Label("时间格式 HH:mm   ·   间隔为 0 时仅在开始时间提醒",9,Muted),13,76,404,27);

            var repeat=Surface(form,18,271,430,86,Color.White,14);
            Put(repeat,Label("每周重复",10,Muted),13,5,180,25);
            int mask=rule.Days;
            for(int i=0;i<7;i++) {
                int bit=1<<i;
                var day=(SmoothButton)Button("周"+"一二三四五六日"[i],()=>{});
                day.Navigation=true;
                day.Selected=(mask&bit)!=0;
                day.Click+=(s,e)=>{mask^=bit;day.Selected=(mask&bit)!=0;day.Invalidate();};
                Put(repeat,day,11+i*58,32,56,39);
            }

            var error=Label("",9,Color.FromArgb(159,47,62));
            Put(form,error,19,363,428,25);
            Rule result=null;
            var save=Button("保存提醒",()=>{
                int a,b,every;
                if(name.Text.Trim().Length==0) {error.Text="请输入提醒名称。";name.Focus();return;}
                if(!ParseClock(start.Text,out a)) {error.Text="请输入有效的开始时间，例如 08:00。";start.Focus();return;}
                if(!int.TryParse(interval.Text,out every)||every<0||every>1439) {error.Text="请输入 0–1439 之间的间隔分钟数。";interval.Focus();return;}
                if(every==0) b=a;
                else if(!ParseClock(end.Text,out b)||b<a) {error.Text="结束时间须有效，且不能早于开始时间。";end.Focus();return;}
                if(mask==0) {error.Text="请至少选择一个星期。";return;}
                result=new Rule{Name=name.Text.Trim(),Enabled=enabled,Days=mask,Start=a,End=b,Every=every,Last=rule.Last};
                form.DialogResult=DialogResult.OK;
            });
            var cancel=Button("取消",()=>form.DialogResult=DialogResult.Cancel);
            Put(form,cancel,245,391,87,34);
            Put(form,save,341,391,106,34);
            form.AcceptButton=save;
            form.CancelButton=cancel;
            form.ActiveControl=save;
            if(preview!=null) form.Shown+=(s,e)=>form.BeginInvoke(new Action(()=>{
                using(var image=new Bitmap(form.Width,form.Height)) {
                    form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                    image.Save(Path.Combine(preview,"ReminderEditor.png"));
                }
                start.Text="29:20";
                save.PerformClick();
                if(error.Text.Length==0||result!=null)throw new InvalidOperationException("Invalid time was accepted.");
                start.Text="08:00";
                save.PerformClick();
            }));
            return form.ShowDialog(owner)==DialogResult.OK?result:null;
        }
    }
    static bool Due(Rule rule,DateTime now) {
        int minute=now.Hour*60+now.Minute, day=((int)now.DayOfWeek+6)%7;
        if(!rule.Enabled||(rule.Days&(1<<day))==0||rule.Last==now)return false;
        if(rule.Every==0)return minute==rule.Start;
        return minute>=rule.Start&&minute<=rule.End&&(minute-rule.Start)%rule.Every==0;
    }
    void Tick() {
        var now=DateTime.Now;
        if(now.Date!=renderedDay)RefreshViews();
        now=now.Date.AddMinutes(now.Hour*60+now.Minute);
        var rules=data.Rules.Where(r=>Due(r,now)).ToArray();
        if(rules.Length==0)return;
        var previous=rules.Select(r=>r.Last).ToArray();
        foreach(var rule in rules)rule.Last=now;
        try {Save();} catch(IOException) {for(int i=0;i<rules.Length;i++)rules[i].Last=previous[i];}
        ShowReminder(string.Join("、",rules.Select(r=>r.Name)));
        // Suppress repeated notifications this minute even when the local file is temporarily unavailable.
        foreach(var rule in rules)rule.Last=now;
    }
    static readonly Color Muted=Color.FromArgb(91,111,135);
    static readonly Font RowTitle=new Font("Microsoft YaHei UI",11,FontStyle.Bold);
    static readonly Font RowDetail=new Font("Microsoft YaHei UI",9);
    static ListBox StyledList(Color background,int height,Action<DrawItemEventArgs,object> draw) {
        var list=new ListBox{BorderStyle=BorderStyle.None,BackColor=background,ForeColor=Ink,
            IntegralHeight=false,DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=height};
        list.DrawItem+=(sender,e)=>{
            using(var brush=new SolidBrush(background))e.Graphics.FillRectangle(brush,e.Bounds);
            if(e.Index>=0) draw(e,list.Items[e.Index]);
        };
        return list;
    }
    static void RowFill(Graphics g,Rectangle bounds,Color color,int radius) {
        if(bounds.Width<radius*2||bounds.Height<radius*2)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var shape=Round(bounds,radius))
        using(var fill=new SolidBrush(color))g.FillPath(fill,shape);
    }
    static void RowText(Graphics g,string text,Font font,Rectangle bounds,Color color,bool right=false) {
        TextRenderer.DrawText(g,text,font,bounds,color,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
            TextFormatFlags.EndEllipsis|(right?TextFormatFlags.Right:TextFormatFlags.Left));
    }
    static void DrawRecentDrink(DrawItemEventArgs e,Drink drink,int rowCount) {
        var g=e.Graphics;
        var b=e.Bounds;
        int x=b.X+18, y=b.Y+b.Height/2;
        bool latest=e.Index==0;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var rail=new Pen(Color.FromArgb(186,218,238),1.5f)) {
            if(!latest)g.DrawLine(rail,x,b.Top,x,y);
            if(e.Index<rowCount-1)g.DrawLine(rail,x,y,x,b.Bottom);
        }
        RowFill(g,new Rectangle(x-11,y-11,22,22),latest?Color.FromArgb(210,236,252):Color.FromArgb(228,245,254),11);
        DrawNavIcon(g,0,x-9,y-9,latest?Blue:Color.FromArgb(92,150,185));
        RowText(g,drink.Time.ToString("HH:mm"),latest?RowTitle:RowDetail,
            new Rectangle(b.X+39,b.Top,67,b.Height),latest?Ink:Muted);
        string amount="+"+drink.Ml.ToString("N0")+" mL";
        int width=TextRenderer.MeasureText(amount,RowTitle).Width+13;
        var volume=new Rectangle(b.Right-width-7,y-13,width,26);
        if(latest)RowFill(g,volume,Color.FromArgb(221,240,253),11);
        RowText(g,amount,latest?RowTitle:RowDetail,Rectangle.Inflate(volume,-5,0),latest?Blue:Ink,true);
    }
    static void DrawDrink(DrawItemEventArgs e,object item) {
        var drink=((RecordRow)item).Drink;
        var b=e.Bounds; var g=e.Graphics;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        RowFill(g,Rectangle.Inflate(b,-2,-3),selected?Color.FromArgb(218,235,253):Color.FromArgb(240,247,253),9);
        RowText(g,"◈",RowDetail,new Rectangle(b.X+12,b.Y,23,b.Height),Blue);
        RowText(g,drink.Time.ToString("HH:mm"),RowDetail,new Rectangle(b.X+37,b.Y,66,b.Height),Muted);
        RowText(g,"+"+drink.Ml.ToString("N0")+" mL",RowTitle,new Rectangle(b.X+103,b.Y,b.Width-116,b.Height),Ink,true);
    }
    static void DrawRule(DrawItemEventArgs e,object item) {
        var rule=(Rule)item; var b=e.Bounds; var g=e.Graphics;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        RowFill(g,Rectangle.Inflate(b,-2,-4),selected?Color.FromArgb(219,236,253):Color.FromArgb(241,247,253),11);
        RowText(g,rule.Name,RowTitle,new Rectangle(b.X+17,b.Y+8,b.Width-120,27),Ink);
        var days=string.Join(" ",Enumerable.Range(0,7).Where(i=>(rule.Days&(1<<i))!=0).Select(i=>"一二三四五六日"[i].ToString()));
        string time=TimeSpan.FromMinutes(rule.Start).ToString(@"hh\:mm");
        if(rule.Every>0)time+="–"+TimeSpan.FromMinutes(rule.End).ToString(@"hh\:mm")+"  ·  每 "+rule.Every+" 分钟";
        RowText(g,time+"  ·  周 "+days,RowDetail,new Rectangle(b.X+17,b.Y+34,b.Width-120,26),Muted);
        RowFill(g,new Rectangle(b.Right-108,b.Y+22,65,29),rule.Enabled?Color.FromArgb(218,244,233):Color.FromArgb(227,233,241),10);
        RowText(g,rule.Enabled?"● 启用":"○ 暂停",RowDetail,new Rectangle(b.Right-99,b.Y+22,55,29),
            rule.Enabled?Color.FromArgb(25,114,85):Muted);
        RowText(g,"›",RowTitle,new Rectangle(b.Right-34,b.Y+22,18,29),Muted);
    }
    class RecordRow {
        public Drink Drink;
        public override string ToString(){return string.Format("{0:HH:mm}       +{1:N0} mL",Drink.Time,Drink.Ml);}
    }
    class ReminderWindow : Form {
        public ReminderWindow() {
            Text="喝水提醒";
            ClientSize=new Size(310,149);
            BackColor=Color.FromArgb(43,68,90);
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            TopMost=true;
            using(var shape=Round(ClientRectangle,15)) Region=new Region(shape);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
    }
    class StatisticsSummary : Control {
        readonly string[] values={"","",""};
        readonly string[] captions={"统计区间","饮水量","记录次数"};
        readonly int[] icons={3,0,1};
        public StatisticsSummary() { DoubleBuffered=true; ResizeRedraw=true; }
        public void UpdateValues(DateTime begin,DateTime end,long water,int count) {
            values[0]=begin==end?begin.ToString("M/d"):begin.ToString("M/d")+" – "+end.ToString("M/d");
            values[1]=water.ToString("N0")+" mL";
            values[2]=count.ToString("N0")+" 次";
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e) {
            var g=e.Graphics;
            g.Clear(Parent.BackColor);
            using(var valueFont=new Font("Segoe UI Semibold",Width>=600?16:13))
            using(var dateFont=new Font("Segoe UI Semibold",Width>=600?15:11))
            using(var rim=new Pen(Color.FromArgb(221,233,246))) {
                const int gap=7;
                for(int i=0;i<3;i++) {
                    int start=i*(Width+gap)/3;
                    int width=(i+1)*(Width+gap)/3-start-gap;
                    var tile=new Rectangle(start,1,width-1,Height-3);
                    RowFill(g,tile,i==1?Color.FromArgb(231,243,254):Color.FromArgb(247,251,255),12);
                    using(var outline=Round(tile,12))g.DrawPath(rim,outline);
                    DrawNavIcon(g,icons[i],start+10,10,i==1?Blue:Muted);
                    RowText(g,captions[i],RowDetail,new Rectangle(start+32,7,width-37,25),Muted);
                    Rectangle number=new Rectangle(start+9,31,width-17,35);
                    if(i==0) {
                        RowText(g,values[i],dateFont,number,Ink);
                    } else {
                        int split=values[i].LastIndexOf(' ');
                        if(split<0)continue;
                        string value=values[i].Substring(0,split);
                        string unit=values[i].Substring(split+1);
                        int unitWidth=TextRenderer.MeasureText(unit,RowDetail).Width;
                        int valueWidth=number.Width-unitWidth;
                        RowText(g,value,valueFont,new Rectangle(number.X,number.Y,valueWidth,number.Height),Ink);
                        int measured=TextRenderer.MeasureText(value,valueFont).Width;
                        RowText(g,unit,RowDetail,new Rectangle(number.X+Math.Min(measured,valueWidth),number.Y+3,unitWidth,number.Height),Muted);
                    }
                }
            }
        }
    }
    class ProgressRing : Control {
        public double Percent;
        readonly bool dark; public ProgressRing(bool dark=false){this.dark=dark;DoubleBuffered=true;SetStyle(ControlStyles.SupportsTransparentBackColor,true);BackColor=Color.Transparent;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            int edge=Math.Min(Width,Height),stroke=Math.Max(8,edge/15);
            var square=new Rectangle(stroke,stroke,edge-2*stroke,edge-2*stroke);
            using(var background=new Pen(dark?Color.FromArgb(89,124,149):Color.FromArgb(221,237,248),stroke))
            using(var pen=new Pen(Color.FromArgb(1,170,224),stroke))
            using(var font=new Font("Segoe UI Semibold",edge/6)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.DrawEllipse(background,square);
                if(Percent>0)g.DrawArc(pen,square,-90,(float)Math.Min(360,Percent*3.6));
                string text=Percent.ToString("0")+"%";
                var measured=g.MeasureString(text,font,int.MaxValue,StringFormat.GenericTypographic);
                float glyphSize=edge>=150?17:12;
                float scale=glyphSize/18f;
                float left=(Width-measured.Width-glyphSize-4)/2f;
                if(left<stroke) left=stroke;
                using(var textBrush=new SolidBrush(dark?Color.White:Ink)) g.DrawString(text,font,textBrush,left,(Height-measured.Height)/2f,StringFormat.GenericTypographic);
                var saved=g.Save();
                g.TranslateTransform(left+measured.Width+4,(Height-glyphSize)/2f);
                g.ScaleTransform(scale,scale);
                using(var drop=new GraphicsPath())
                using(var fill=new SolidBrush(dark?Color.FromArgb(122,192,217):Color.FromArgb(149,206,228))) {
                    drop.AddBezier(9,1,7,5,3,8,3,12);
                    drop.AddBezier(3,12,3,19,15,19,15,12);
                    drop.AddBezier(15,12,15,8,11,5,9,1);
                    drop.CloseFigure();
                    g.FillPath(fill,drop);
                }
                g.Restore(saved);
            }
        }
    }
    class Trend : Control {
        public int Target; public long[] Values=new long[0];
        public string[] Labels=new string[0];
        public Trend(){DoubleBuffered=true;BackColor=Color.White;}
        protected override void OnPaint(PaintEventArgs e){
            if(Values.Length==0)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var rect=new Rectangle(62,20,Width-86,Height-55);
            long max=Math.Max(Math.Max(1,Values.Max()),(long)(Target*1.12));
            using(var grid=new Pen(Color.FromArgb(228,236,244)))
            using(var line=new Pen(Blue,2.5f))
            using(var fill=new SolidBrush(Color.FromArgb(48,45,160,232)))
            using(var dots=new SolidBrush(Blue)){
                for(int i=0;i<=4;i++){
                    int y=rect.Bottom-i*rect.Height/4;
                    g.DrawLine(grid,rect.Left,y,rect.Right,y);
                    TextRenderer.DrawText(g,(max*i/4).ToString("N0"),Font,new Rectangle(0,y-10,57,20),Ink,TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
                }
                if(Target>0) {
                    float y=rect.Bottom-Target*rect.Height/(float)max;
                    using(var guide=new Pen(Color.FromArgb(104,152,195))) {
                        guide.DashStyle=DashStyle.Dash;
                        g.DrawLine(guide,rect.Left,y,rect.Right,y);
                    }
                }
                var points=Values.Select((v,i)=>new PointF(rect.Left+i*rect.Width/(float)Math.Max(1,Values.Length-1),rect.Bottom-v*rect.Height/(float)max)).ToArray();
                if(points.Length>1){
                    var shade=points.Concat(new[]{new PointF(rect.Right,rect.Bottom),new PointF(rect.Left,rect.Bottom)}).ToArray();
                    g.FillPolygon(fill,shade);g.DrawLines(line,points);
                }
                int step=(Values.Length+6)/7;
                for(int i=0;i<points.Length;i++){
                    var p=points[i];g.FillEllipse(dots,p.X-3,p.Y-3,6,6);
                    if(i%step==0)TextRenderer.DrawText(g,Labels[i],Font,new Rectangle((int)p.X-26,rect.Bottom+8,52,22),Ink,TextFormatFlags.HorizontalCenter);
                }
            }
        }
    }
}

































