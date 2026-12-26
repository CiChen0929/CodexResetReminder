using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Globalization;
using Microsoft.Win32;

class Reminder {
    static bool chinese=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
    static string T(string zh,string en){return chinese?zh:en;}
    static string UiFont {get{return T("Microsoft YaHei UI","Segoe UI");}}
    public class Window { public int window_minutes; public long resets_at; public double used_percent; }
    class Entry { public DateTimeOffset timestamp; public Window primary,secondary; }
    static string home = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    static string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexResetReminder");
    static string state = Path.Combine(folder,"timer.txt");
    const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", name = "CodexResetReminder";
    static readonly byte[] block=new byte[16384], line=new byte[32768];
    static string lastPath;
    static long lastLength,lastWrite;
    static NotifyIcon tray;
    static ToolStripMenuItem status, startup;
    static long pending, sent, used=-1;
    static bool Early(long now,long old,long next,long before,long after) {
        return old>now && next>now && Math.Abs(next-old)>60 && before>after && after>=0;
    }
    static DateTimeOffset latest=DateTimeOffset.FromUnixTimeSeconds(0);
    static string percent="";
    static Form popup;
    static string Local(long t) {return DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString("MM/dd HH:mm:ss",CultureInfo.InvariantCulture);}
    // Only inspect compact token_count events. Never decode the surrounding chat log.
    static string Field(string text,string name){
        string key="\""+name+"\":";
        int i=text.IndexOf(key,StringComparison.Ordinal);
        if(i<0)return "";
        i+=key.Length;
        int end=i;
        while(end<text.Length && text[end]!=',' && text[end]!='}')end++;
        return text.Substring(i,end-i).Trim(' ','"');
    }
    static Window ReadWindow(string text,string name,int minutes){
        string key="\""+name+"\":{";
        int i=text.IndexOf(key,StringComparison.Ordinal);
        if(i<0)return null;
        i+=key.Length;
        int end=text.IndexOf('}',i);
        if(end<0)return null;
        string data=text.Substring(i,end-i);
        long reset;double percent;
        if(Field(data,"window_minutes")!=minutes.ToString() ||
           !long.TryParse(Field(data,"resets_at"),out reset) || reset<=0 || reset>253402300799L ||
           !double.TryParse(Field(data,"used_percent"),NumberStyles.Float,CultureInfo.InvariantCulture,out percent) ||
           !(percent>=0 && percent<=100))return null;
        return new Window {window_minutes=minutes,resets_at=reset,used_percent=percent};
    }
    static Entry ParseLine(int count){
        const string marker="\"payload\":{\"type\":\"token_count\"";
        int start=line.Length-count;
        for(int i=start;i<=line.Length-marker.Length && i<start+512;i++){
            if(line[i]!='"')continue;
            int j=1;
            while(j<marker.Length && line[i+j]==marker[j])j++;
            if(j!=marker.Length)continue;
            string text=Encoding.UTF8.GetString(line,start,count);
            DateTimeOffset stamp;
            if(!text.StartsWith("{\"timestamp\":",StringComparison.Ordinal) ||
               !DateTimeOffset.TryParse(Field(text,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp))return null;
            int k=text.IndexOf("\"rate_limits\":{",StringComparison.Ordinal);
            if(k<0)return null;
            string limits=text.Substring(k);
            if(Field(limits,"limit_id")!="codex")return null;
            var w=ReadWindow(limits,"primary",300);
            if(w==null)return null;
            return new Entry {timestamp=stamp,primary=w,secondary=ReadWindow(limits,"secondary",10080)};
        }
        return null;
    }
    static Entry ReadLast(FileInfo f){
        using(var stream=f.Open(FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            long pos=stream.Length,stop=Math.Max(0,pos-8388608);
            int count=0;
            while(pos>stop){
                int n=(int)Math.Min(block.Length,pos-stop);
                pos-=n;stream.Position=pos;
                for(int read=0;read<n;){
                    int got=stream.Read(block,read,n-read);
                    if(got==0)return null;
                    read+=got;
                }
                for(int i=n-1;i>=0;i--){
                    if(block[i]==10){
                        if(count>0 && count<=line.Length){
                            var e=ParseLine(count);
                            if(e!=null)return e;
                        }
                        count=0;
                    }else if(++count<=line.Length)line[line.Length-count]=block[i];
                }
            }
            return stop==0 && count>0 && count<=line.Length?ParseLine(count):null;
        }
    }
    static void Scan() {
        var files=new DirectoryInfo(Path.Combine(home,"sessions")).EnumerateFiles("*.jsonl",SearchOption.AllDirectories)
            .Where(f=>f.LastWriteTimeUtc>DateTime.UtcNow.AddDays(-7)).OrderByDescending(f=>f.LastWriteTimeUtc);
        foreach(var f in files) {
            if(f.LastWriteTimeUtc<latest.UtcDateTime.AddSeconds(-2)) break;
            try {
                if(f.FullName==lastPath && f.Length==lastLength && f.LastWriteTimeUtc.Ticks==lastWrite)continue;
                var e=ReadLast(f);
                if(e!=null){lastPath=f.FullName;lastLength=f.Length;lastWrite=f.LastWriteTimeUtc.Ticks;}
                if(e==null || e.timestamp<=latest) continue;
                latest=e.timestamp;
                var w=e.primary;
                var weekly=e.secondary;
                week=weekly!=null && weekly.window_minutes==10080?weekly:null;
                pending=w.resets_at;
                used=(long)w.used_percent;
                percent=T("  ·  已用 "," · Used ")+w.used_percent+"%";
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
    class Notice:Form {protected override bool ShowWithoutActivation {get{return true;}}}
    static void ShowNotice(long time,bool test,bool early=false) {
        if(popup!=null && !popup.IsDisposed) popup.Close();
        popup=new Notice {Text=test?T("Codex 提醒预览","Codex reminder preview"):T("Codex 用量提醒","Codex usage reminder"),TopMost=true,ShowInTaskbar=false,
            FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.Manual,
            ClientSize=new Size(380,153),BackColor=Color.White,Font=new Font(UiFont,14,GraphicsUnit.Pixel)};
        popup.Controls.Add(new Label {Text=early?T("检测到五小时额度提前重置","Early reset detected"):T("五小时额度已到重置时间","5-hour reset time reached"),AutoSize=true,Location=new Point(18,14),
            Font=new Font(UiFont,19,FontStyle.Bold,GraphicsUnit.Pixel),ForeColor=Color.FromArgb(12,105,83)});
        popup.Controls.Add(new Label {Text=(test?T("示例","Preview"):early?T("检测时间","Detected"):T("预计重置","Expected"))+"   "+Local(time)+T("   ·   以 Codex 显示为准","  ·  Check Codex"),AutoSize=true,Location=new Point(19,78)});
        popup.Controls.Add(new Label {Text=test?T("这是试听示例，当前额度没有变化。","Preview only. Your usage is unchanged."):T("可以继续使用 Codex 了。","You can try using Codex again."),AutoSize=true,Location=new Point(19,49),ForeColor=Color.FromArgb(34,45,53)});
        var ok=new Button {Text=T("知道了","Got it"),Location=new Point(266,108),Size=new Size(94,32)};
        ok.Click+=delegate {popup.Close();};
        popup.Controls.Add(ok);
        var area=Screen.PrimaryScreen.WorkingArea;
        popup.Location=new Point(area.Right-popup.Width-16,area.Bottom-popup.Height-16);
        popup.Show();
        if(!early)Ring();
    }
    static bool Due(long now,long t,long last) {return t>last && now>=t;}
    static void Check() {
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long old=pending, previous=sent, before=used;
        bool failed=false;
        try {Scan();} catch(Exception) {failed=true;}
        long due=Due(now,pending,sent)?pending:(Due(now,old,sent)?old:0);
        if(due>0){ShowNotice(due,false);sent=due;}
        if(!failed && Early(now,old,pending,before,used)) ShowNotice(now,false,true);
        if(old!=pending || before!=used || previous!=sent || !File.Exists(state))
            try {File.WriteAllText(state,pending+" "+sent+" "+used);} catch(IOException) {}
        status.Text=pending>now?T("预计重置 ","Reset ")+Local(pending)+percent:T("等待新一轮用量记录","Waiting for usage data");
        unavailable=failed; UpdatePanel(); if(details!=null && !details.IsDisposed)details.Invalidate(); if(failed) status.Text+=T("（日志不可用）"," (logs unavailable)");
        string summary=T("Codex 五小时额度\n","Codex 5h\n")+status.Text;
        tray.Text=summary.Length>63?summary.Substring(0,63):summary;
    }
    static Window week;
    static UsageView details;
    class UsageView:Form {
        public UsageView(){
            Text=T("Codex 用量详情","Codex usage details");BackColor=ink;DoubleBuffered=true;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))ClientSize=new Size((int)(360*g.DpiX/96),(int)(266*g.DpiY/96));
        }
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();else base.OnKeyDown(e);}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);DrawDetails(e.Graphics,ClientSize.Width/360f);
        }
    }
    static void DrawDetails(Graphics g,float scale){
        g.ScaleTransform(scale,scale);
        g.Clear(ink);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using(var head=new Font(UiFont,15,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var small=new Font(UiFont,12,GraphicsUnit.Pixel))
        using(var muted=new SolidBrush(Color.FromArgb(187,191,204)))
        using(var right=new StringFormat{Alignment=StringAlignment.Far})
        using(var rule=new Pen(Color.FromArgb(53,55,65))){
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for(int i=0;i<2;i++){
                int y=20+i*104;
                long end=i==0?pending:week==null?0:week.resets_at;
                double amount=i==0?used:week==null?-1:week.used_percent;
                bool valid=end>now && amount>=0 && amount<=100;
                var color=i==0?Color.FromArgb(129,234,198):Color.FromArgb(169,188,255);
                using(var bright=new SolidBrush(color))
                using(var track=new Pen(Color.FromArgb(57,60,71),6))
                using(var bar=new Pen(color,6)){
                    g.DrawString(i==0?T("五小时额度","5-hour limit"):T("每周额度","Weekly limit"),head,Brushes.White,20,y);
                    g.DrawString(valid?T("剩余 ","Remaining ")+(100-amount).ToString("0.#")+"%":T("等待更新","Pending"),head,bright,340,y,right);
                    track.StartCap=track.EndCap=bar.StartCap=bar.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawLine(track,24,y+38,336,y+38);
                    if(valid && amount<100)g.DrawLine(bar,24,y+38,24+312*(float)(100-amount)/100,y+38);
                    if(valid){
                        g.DrawString(T("已用 ","Used ")+amount.ToString("0.#")+"%",small,muted,20,y+52);
                        g.DrawString(T("预计重置  ","Reset  ")+Local(end),small,muted,340,y+52,right);
                    }else g.DrawString(end>0?T("已到预计重置时间，等待新记录","Reset time reached. Waiting for new usage data."):T("暂无用量记录","No usage data yet"),small,muted,20,y+52);
                }
            }
            g.DrawLine(rule,22,106,338,106);g.DrawLine(rule,22,215,338,215);
            g.DrawString(unavailable?T("读取失败，正在重试","Read failed. Retrying…"):latest.ToUnixTimeSeconds()>0?T("本机记录  ","Local data  ")+latest.LocalDateTime.ToString("MM/dd HH:mm:ss",CultureInfo.InvariantCulture):T("等待本机记录","Waiting for local data"),small,muted,20,231);
            g.DrawString(T("每 15 秒检查","Checks every 15s"),small,muted,340,231,right);
        }
    }
    static void OpenDetails(){
        Check();
        if(details==null || details.IsDisposed)details=new UsageView();
        details.Show();details.WindowState=FormWindowState.Normal;details.Activate();
    }
    static Form panel;
    static bool unavailable;
    static ToolTip tip=new ToolTip {InitialDelay=250,ReshowDelay=100,AutoPopDelay=10000};
    static string value="",clockText="",hint="";
    static int balance;
    static readonly Color ink=Color.FromArgb(24,25,30);
    const int W=112,H=30;
    static Bitmap Render(int width,int height){
        var result=new Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using(var hi=new Bitmap(width*4,height*4,System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        using(var g=Graphics.FromImage(hi)){
            g.ScaleTransform(hi.Width/(float)W,hi.Height/(float)H);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAlias;
            Color accent=balance<0?Color.Silver:balance<=10?Color.FromArgb(255,171,123):Color.FromArgb(129,234,198);
            using(var fill=new SolidBrush(ink))
            using(var light=new SolidBrush(Color.FromArgb(245,246,249)))
            using(var dim=new SolidBrush(Color.FromArgb(190,194,207)))
            using(var line=new Pen(Color.FromArgb(149,155,171),1.1f))
            using(var track=new Pen(Color.FromArgb(61,67,75),2.1f))
            using(var progress=new Pen(accent,2.1f))
            using(var font=new Font("Segoe UI Semibold",12.5f,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat(StringFormat.GenericTypographic){Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            using(var path=new System.Drawing.Drawing2D.GraphicsPath()){
                path.AddArc(0,0,H,H,90,180);path.AddArc(W-H,0,H,H,270,180);path.CloseFigure();
                g.FillPath(fill,path);
                progress.StartCap=progress.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                g.DrawEllipse(track,10,9.5f,11,11);
                if(balance>0)g.DrawArc(progress,10,9.5f,11,11,-90,3.6f*balance);
                g.DrawString(value,font,light,new PointF(38,14.35f),fmt);
                g.DrawEllipse(line,60,10,10,10);
                line.StartCap=line.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                g.DrawLines(line,new PointF[]{new PointF(65,12),new PointF(65,15),new PointF(67,16)});
                g.DrawString(clockText,font,dim,new PointF(88,14.35f),fmt);
            }
            using(var dest=Graphics.FromImage(result)){
                dest.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                dest.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                dest.DrawImage(hi,new Rectangle(0,0,width,height),0,0,hi.Width,hi.Height,GraphicsUnit.Pixel);
            }
        }
        return result;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    class Badge:Notice {
        [System.Runtime.InteropServices.DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dst,ref Point p,ref Size size,IntPtr src,ref Point zero,int key,ref int blend,int flags);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x80000;return p;}}
        public void PaintLayer(){
            using(var bmp=Render(Width,Height)){
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero), h=bmp.GetHbitmap(Color.FromArgb(0)),old=SelectObject(dc,h);
                try{
                    var p=Location;var size=Size;var zero=Point.Empty;int blend=0x01ff0000;
                    if(!UpdateLayeredWindow(Handle,IntPtr.Zero,ref p,ref size,dc,ref zero,0,ref blend,2))
                        throw new System.ComponentModel.Win32Exception();
                }finally{SelectObject(dc,old);DeleteObject(h);DeleteDC(dc);}
            }
        }
    }
    static byte[] Chimes() {
        const int rate=24000, n=rate*3/2;
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
            w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+n*2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);
            w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));w.Write(n*2);
            for(int i=0;i<n;i++){
                double t=(i%(rate/2))/(double)rate;
                double v=t>=.32?0:Math.Min(1,t*160)*Math.Exp(-8*t)*Math.Min(1,(.32-t)*60);
                w.Write((short)(15000*v*Math.Sin(2*Math.PI*880*t)));
            }
            return m.ToArray();
        }
    }
    static void Ring(){
        System.Threading.ThreadPool.QueueUserWorkItem(delegate {
            try {using(var stream=new MemoryStream(Chimes()))using(var player=new System.Media.SoundPlayer(stream))player.PlaySync();}
            catch(Exception){for(int i=0;i<3;i++){System.Media.SystemSounds.Asterisk.Play();System.Threading.Thread.Sleep(1000);}}
        });
    }
    static string position=Path.Combine(folder,"position.txt");
    static void Drag(Control c){
        Point start=Point.Empty;
        c.Cursor=Cursors.SizeAll;
        c.MouseDown+=(s,e)=>{if(e.Button==MouseButtons.Left)start=panel.PointToClient(Cursor.Position);};
        c.MouseMove+=(s,e)=>{if(e.Button==MouseButtons.Left && c.Capture){
            var a=Screen.FromPoint(Cursor.Position).WorkingArea;
            panel.Location=new Point(Math.Max(a.Left,Math.Min(a.Right-panel.Width,Cursor.Position.X-start.X)),Math.Max(a.Top,Math.Min(a.Bottom-panel.Height,Cursor.Position.Y-start.Y)));
        }};
        c.MouseUp+=(s,e)=>{try{File.WriteAllText(position,panel.Left+" "+panel.Top);}catch(IOException){}};
    }
    static long cachedEnd,cachedMinute;
    static string cachedClock;
    static bool cachedFail;
    static void UpdatePanel(){
        if(panel==null)return;
        long left=pending-DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        bool active=left>0 && used>=0;
        int next=active?(int)Math.Max(0,Math.Min(100,100-used)):-1;
        if(next==balance && clockText!="" && left>=60 && clockText==cachedClock && pending==cachedEnd && (left+59)/60==cachedMinute && unavailable==cachedFail)return;
        string time=active?(left<60?left+"s":TimeSpan.FromMinutes(Math.Ceiling(left/60.0)).ToString(@"h\:mm")):"-:--";
        if(next!=balance || clockText!=time){
            balance=next;value=active?balance+"%":"--";clockText=time;if(panel.Visible)((Badge)panel).PaintLayer();
        }
        cachedEnd=pending;cachedMinute=(left+59)/60;cachedClock=time;cachedFail=unavailable;
        string detail=T("Codex 五小时额度","Codex 5h · ")+(active?T("剩余 ","Remaining ")+balance+T("%\n预计重置 ","%\nReset ")+Local(pending):T(" · 等待新记录","Waiting for data"))+
            (unavailable?T("\n读取失败，正在重试","\nRead failed. Retrying…"):"")+T("\n拖动定位 · 右键菜单 · 双击隐藏","\nDrag to move · Right-click for menu · Double-click to hide");
        if(detail!=hint){hint=detail;tip.SetToolTip(panel,hint);}
    }
    static void OpenPanel(){
        if(panel==null){
            float scale;using(var screen=Graphics.FromHwnd(IntPtr.Zero))scale=screen.DpiX/96f;
            panel=new Badge {Text=T("Codex 用量悬浮窗","Codex usage widget"),ClientSize=new Size((int)Math.Round(W*scale),(int)Math.Round(H*scale)),TopMost=true,ShowInTaskbar=true,
                FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,BackColor=ink,ContextMenuStrip=tray.ContextMenuStrip};
            var a=Screen.PrimaryScreen.WorkingArea;
            panel.Location=new Point(a.Right-panel.Width-20,a.Top+24);
            try{
                if(File.Exists(position)){
                    var p=File.ReadAllText(position).Split(' ');
                    int x,y;
                    if(p.Length==2 && int.TryParse(p[0],out x) && int.TryParse(p[1],out y) &&
                       Screen.AllScreens.Any(sc=>sc.WorkingArea.Contains(new Rectangle(x,y,panel.Width,panel.Height))))panel.Location=new Point(x,y);
                }
            }catch(IOException){}
            panel.FormClosing+=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;panel.Hide();}};
            Drag(panel);
            panel.MouseDoubleClick+=(s,e)=>{if(e.Button==MouseButtons.Left)panel.Hide();};
        }
        UpdatePanel();((Badge)panel).PaintLayer();panel.Show();panel.BringToFront();
    }
    [STAThread] static int Main(string[] args) {
        SetProcessDPIAware();
        if(args.Contains("--preview")){
            balance=32;value="32%";clockText="4:21";
            using(var badge=Render(W,H)){badge.Save("badge.png");
                using(var bmp=new Bitmap(300,70))using(var g=Graphics.FromImage(bmp)){
                    g.Clear(Color.FromArgb(241,243,247));g.FillRectangle(Brushes.Black,150,0,150,70);
                    g.DrawImageUnscaled(badge,19,20);g.DrawImageUnscaled(badge,169,20);bmp.Save("contrast.png");
                }
            }
            using(var big=Render(336,90)){big.Save("detail.png");}
            return 0;
        }
        if(args.Contains("--wav")){File.WriteAllBytes("sample.wav",Chimes());return 0;}
        if(args.Contains("--details-preview")){
            if(args.Length==2)chinese=CultureInfo.GetCultureInfo(args[1]).TwoLetterISOLanguageName=="zh";
            Scan();
            using(var bmp=new Bitmap(360,266))using(var g=Graphics.FromImage(bmp)){DrawDetails(g,1);bmp.Save("details.png");}
            return 0;
        }
        if(args.Contains("--check")) {
            Scan();
            Console.WriteLine("Next: "+Local(pending)+percent+" weekly "+(week==null?"n/a":week.used_percent+"% "+Local(week.resets_at)));
            return Early(100,200,900,88,1) && !Early(100,200,200,88,1) && !Early(200,200,900,88,1) && pending>0 && Due(100,100,0) && !Due(99,100,0) && !Due(101,100,100) && Due(90100,100,0) && !Due(90100,100,100)?0:1;
        }
        bool first;
        using(var wake=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,@"Local\CodexReminderOpen"))
        using(var mutex=new System.Threading.Mutex(true,@"Local\CodexResetReminder",out first)) {
            if(!first){wake.Set();return 0;}
            Directory.CreateDirectory(folder);
            if(File.Exists(state)) {
                var parts=File.ReadAllText(state).Split(' ');
                if(parts.Length>=2){long.TryParse(parts[0],out pending);long.TryParse(parts[1],out sent);if(parts.Length>2)long.TryParse(parts[2],out used);}
            }
            Application.EnableVisualStyles();
            var menu=new ContextMenuStrip();
            status=new ToolStripMenuItem(T("读取中","Loading…")){Enabled=false};
            menu.Items.Add(status);
            menu.Items.Add(T("用量详情","Usage details"),null,delegate {OpenDetails();});
            var show=menu.Items.Add(T("显示悬浮窗","Show widget"),null,delegate {OpenPanel();});
            var hide=menu.Items.Add(T("隐藏悬浮窗","Hide widget"),null,delegate {if(panel!=null)panel.Hide();});
            menu.Opening+=delegate {hide.Visible=panel!=null && panel.Visible;show.Visible=panel==null || !panel.Visible;};
            menu.Items.Add(T("试听三声","Play three chimes"),null,delegate {Ring();});
            menu.Items.Add(T("预览提醒","Preview reminder"),null,delegate {ShowNotice(DateTimeOffset.Now.ToUnixTimeSeconds(),true);});
            startup=new ToolStripMenuItem(T("登录时启动","Start at sign-in"));
            using(var key=Registry.CurrentUser.CreateSubKey(run)) startup.Checked=key.GetValue(name)!=null;
            startup.Click+=delegate {
                using(var key=Registry.CurrentUser.CreateSubKey(run)) {
                    if(startup.Checked)key.DeleteValue(name,false);
                    else key.SetValue(name,"\""+Application.ExecutablePath+"\" --tray");
                    startup.Checked=!startup.Checked;
                }
            };
            menu.Items.Add(startup);
            menu.Items.Add(T("退出","Exit"),null,delegate {Application.Exit();});
            using(tray=new NotifyIcon {Icon=SystemIcons.Information,ContextMenuStrip=menu,Visible=true})
            using(var timer=new Timer {Interval=15000}) {
                Check();
                timer.Tick+=delegate {Check();};
                timer.Start();
                tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)OpenPanel();};
                var pulse=new Timer {Interval=750};
                bool initial=!args.Contains("--tray");
                pulse.Tick+=delegate {
                    if(initial || wake.WaitOne(0)){initial=false; OpenPanel();if(args.Contains("--details") && details==null)OpenDetails();}
                    if(Due(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),pending,sent))Check();
                    else if(panel!=null && panel.Visible)UpdatePanel();
                };
                pulse.Start();
                Application.Run();
            }
        }
        return 0;
    }
}
