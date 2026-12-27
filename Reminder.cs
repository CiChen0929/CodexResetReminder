using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Globalization;
using Microsoft.Win32;

[assembly:System.Reflection.AssemblyVersion("1.3.1.0")]
[assembly:System.Reflection.AssemblyFileVersion("1.3.1.0")]
[assembly:System.Reflection.AssemblyProduct("Codex Reset Reminder")]
class Reminder {
    static bool chinese=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="zh";
    static string T(string zh,string en){return chinese?zh:en;}
    static string UiFont {get{return T("Microsoft YaHei UI","Segoe UI");}}
    public class Window { public int window_minutes; public long resets_at; public double used_percent; }
    class Entry { public string identity,label; public DateTimeOffset timestamp; public Window primary,secondary; }
    static string home = Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    static string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexResetReminder");
    static string state = Path.Combine(folder,"timer.txt");
    const string run = @"Software\Microsoft\Windows\CurrentVersion\Run", name = "CodexResetReminder";
    static readonly byte[] block=new byte[16384], line=new byte[32768];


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
    class Stamp {public long size,ticks;}
    static readonly System.Collections.Generic.Dictionary<string,Stamp> seen=new System.Collections.Generic.Dictionary<string,Stamp>();
    static bool live,checking,liveFailed;
    static long nextPoll;
    static Entry incoming;
    static void ApplyEntry(Entry e,bool fromServer){
        if(e==null || e.timestamp<latest)return;
        if(!fromServer && e.timestamp<DateTimeOffset.UtcNow.AddMinutes(-3) &&
           (pending>0 || e.primary.resets_at<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()))return;
        if(!fromServer && !Stale()){
            if(e.primary.resets_at==pending && e.primary.used_percent<used)return;
            if(e.primary.resets_at!=pending && pending>DateTimeOffset.UtcNow.ToUnixTimeSeconds() && live){
                if(!checking && nextPoll-DateTimeOffset.UtcNow.ToUnixTimeSeconds()<50)nextPoll=0;
                return;
            }
            if(week!=null && week.resets_at>DateTimeOffset.UtcNow.ToUnixTimeSeconds() &&
               (e.secondary==null || (e.secondary.resets_at==week.resets_at && e.secondary.used_percent<week.used_percent)))e.secondary=week;
        }
        latest=e.timestamp;live=fromServer;week=e.secondary;
        pending=e.primary.resets_at;
        used=(long)e.primary.used_percent;
        percent=T("  ·  已用 "," · Used ")+used+"%";
    }
    static void Scan(){
        // Windows may defer LastWriteTime updates until the writer closes the handle.
        // Compare lengths as well; sort by event timestamp, never by filesystem time.
        var dir=new DirectoryInfo(Path.Combine(home,"sessions"));
        if(!dir.Exists)return;
        if(seen.Count>2048)seen.Clear();
        Entry newest=null;
        foreach(var f in dir.EnumerateFiles("*.jsonl",SearchOption.AllDirectories)){
            if(f.LastWriteTimeUtc<DateTime.UtcNow.AddDays(-7) && !seen.ContainsKey(f.FullName))continue;
            try{
                Stamp last;
                long length=f.Length,ticks=f.LastWriteTimeUtc.Ticks;
                if(seen.TryGetValue(f.FullName,out last) && last.size==length && last.ticks==ticks)continue;
                var e=ReadLast(f);
                seen[f.FullName]=new Stamp{size=length,ticks=ticks};
                if(e!=null && e.timestamp>latest && e.timestamp<=DateTimeOffset.UtcNow.AddSeconds(2) && (newest==null || newest.timestamp<e.timestamp))newest=e;
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        if(newest!=null)ApplyEntry(newest,false);
    }
    // Ask Windows for the registered Store package. No running UI or PATH lookup required.
    const string family="OpenAI.Codex_2p2nqsd0c76g0";
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref int count,IntPtr names,ref int chars,IntPtr buffer);
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagePathByFullName(string full,ref int size,StringBuilder path);
    static string FindCodex(){
        int count=0,chars=0;
        if(GetPackagesByPackageFamily(family,ref count,IntPtr.Zero,ref chars,IntPtr.Zero)!=122 ||
           count<1 || count>128 || chars<1 || chars>131072)return null;
        var names=System.Runtime.InteropServices.Marshal.AllocHGlobal(count*IntPtr.Size);
        var buffer=System.Runtime.InteropServices.Marshal.AllocHGlobal(chars*2);
        try{
            if(GetPackagesByPackageFamily(family,ref count,names,ref chars,buffer)!=0)return null;
            for(int i=0;i<count;i++){
                var ptr=System.Runtime.InteropServices.Marshal.ReadIntPtr(names,i*IntPtr.Size);
                string full=System.Runtime.InteropServices.Marshal.PtrToStringUni(ptr);
                int size=2048;var path=new StringBuilder(size);
                if(GetPackagePathByFullName(full,ref size,path)!=0)continue;
                string exe=Path.Combine(path.ToString(),@"app\resources\codex.exe");
                if(File.Exists(exe))return exe;
            }
        }finally{
            System.Runtime.InteropServices.Marshal.FreeHGlobal(names);
            System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
        }
        return null;
    }
    static string accountFile=Path.Combine(folder,"account.txt");
    static string lastAccount="",accountLabel="",reason="";
    static bool paused,awaitingAccount=true;
    static string Identity(string email,string workspace){
        using(var hash=System.Security.Cryptography.SHA256.Create()){
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
                email.Trim().ToLowerInvariant()+"\n"+workspace))).Replace("-","");
        }
    }
    static void LoadLastAccount(){
        try{
            if(File.Exists(accountFile)){
                lastAccount=File.ReadAllText(accountFile).Trim();
                if(lastAccount.Length!=0 && lastAccount.Length!=64)lastAccount="invalid";
            }
        }catch(Exception){lastAccount="invalid";}
    }
    static string Mask(string email){
        int at=email.IndexOf('@');
        return at>0?email.Substring(0,1)+"***"+email.Substring(at):"ChatGPT";
    }
    static void ClearUsage(){
        live=false;latest=DateTimeOffset.FromUnixTimeSeconds(0);week=null;
        pending=sent=snoozeUntil=snoozeOrigin=0;used=-1;percent="";accountLabel="";
        if(popup!=null && !popup.IsDisposed)popup.Close();
        StopAlert();
    }
    static Entry QueryLimits(Action<Entry> identified=null){
        string exe=FindCodex();
        if(exe==null)return null;
        string id="",label="";
        var psi=new System.Diagnostics.ProcessStartInfo(exe,"app-server --listen stdio://"){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,WorkingDirectory=folder,StandardOutputEncoding=Encoding.UTF8};
        using(var p=System.Diagnostics.Process.Start(psi)){
            try{
                p.BeginErrorReadLine();
                p.StandardInput.AutoFlush=true;
                p.StandardInput.WriteLine("{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"usage_widget\",\"version\":\"1.3.1\"}}}");
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<32;i++){
                    var task=p.StandardOutput.ReadLineAsync();
                    if(!task.Wait(Math.Max(1,12000-(int)watch.ElapsedMilliseconds)) || task.Result==null)return null;
                    string data=task.Result;
                    if(data.StartsWith("{\"id\":1,\"result\":",StringComparison.Ordinal)){
                        p.StandardInput.WriteLine("{\"method\":\"initialized\"}");
                        p.StandardInput.WriteLine("{\"id\":3,\"method\":\"account/read\",\"params\":{\"refreshToken\":false}}");
                    }else if(data.StartsWith("{\"id\":3,\"result\":",StringComparison.Ordinal)){
                        string email=Field(data,"email");
                        if(!email.Contains("@"))return new Entry{identity=""};
                        id=Identity(email,Field(data,"workspaceName"));label=Mask(email);
                        if(identified!=null)identified(new Entry{identity=id,label=label});
                        p.StandardInput.WriteLine("{\"id\":2,\"method\":\"account/rateLimits/read\",\"params\":{}}");
                    }else if(data.StartsWith("{\"id\":2,\"result\":",StringComparison.Ordinal)){
                        int offset=data.IndexOf("\"rateLimits\":{",StringComparison.Ordinal);
                        if(offset<0)return null;
                        data=data.Substring(offset);
                        if(Field(data,"limitId")!="codex")return null;
                        data=data.Replace("\"usedPercent\":","\"used_percent\":").Replace("\"resetsAt\":","\"resets_at\":").Replace("\"windowDurationMins\":","\"window_minutes\":");
                        var w=ReadWindow(data,"primary",300);
                        if(w==null)return null;
                        return new Entry{identity=id,label=label,timestamp=DateTimeOffset.UtcNow,primary=w,secondary=ReadWindow(data,"secondary",10080)};
                    }else if(data.Contains("\"error\":") && data.StartsWith("{\"id\":",StringComparison.Ordinal))return null;
                }
                return null;
            }finally{
                try{p.StandardInput.Close();}catch(IOException){}
                if(!p.WaitForExit(1200))p.Kill();
            }
        }
    }
    static void FollowAccount(Entry item){
        string id=item.identity??"";
        awaitingAccount=false;
        paused=id.Length==0;
        reason=paused?T("请登录 Codex","Sign in to Codex"):"";
        if(lastAccount!=id || (paused && (pending!=0 || snoozeUntil!=0))){
            ClearUsage();
            SaveState();
            lastAccount=id;
            try{File.WriteAllText(accountFile,id);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        accountLabel=paused?"":item.label;
    }
    static void HandleAccount(Entry item){
        incoming=null;
        if(item!=null){
            FollowAccount(item);
            if(!paused && item.primary!=null)incoming=item;
        }
        liveFailed=incoming==null && !paused;
    }
    static void Poll(bool force){
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(checking || (!force && now<nextPoll))return;
        checking=true;nextPoll=now+60;
        if(details!=null && !details.IsDisposed)details.PaintLayer();
        var worker=new System.ComponentModel.BackgroundWorker{WorkerReportsProgress=true};
        worker.ProgressChanged+=delegate(object sender,System.ComponentModel.ProgressChangedEventArgs args){
            FollowAccount((Entry)args.UserState);
            Check();
        };
        worker.DoWork+=delegate(object sender,System.ComponentModel.DoWorkEventArgs args){args.Result=QueryLimits(delegate(Entry e){worker.ReportProgress(0,e);});};
        worker.RunWorkerCompleted+=delegate(object sender,System.ComponentModel.RunWorkerCompletedEventArgs args){
            checking=false;
            HandleAccount(args.Error==null?args.Result as Entry:null);
            worker.Dispose();
            Check();
        };
        worker.RunWorkerAsync();
    }
    static bool Stale(){return latest<DateTimeOffset.UtcNow.AddMinutes(-3);}
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr LoadImage(IntPtr module,IntPtr id,uint kind,int w,int h,uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
    static Icon LoadMark(int size){
        var module=System.Runtime.InteropServices.Marshal.GetHINSTANCE(typeof(Reminder).Module);
        // The compiler assigns the application's main icon resource ID 32512.
        IntPtr h=LoadImage(module,new IntPtr(32512),1,size,size,0x8000);
        return h==IntPtr.Zero?Icon.ExtractAssociatedIcon(Application.ExecutablePath):Icon.FromHandle(h);
    }
    static class AppIcons {
        public static readonly Icon Small=LoadMark(SystemInformation.SmallIconSize.Width);
        public static readonly Icon Large=LoadMark(SystemInformation.IconSize.Width);
    }
    class WidgetForm:Form {
        public WidgetForm(){Icon=AppIcons.Large;}
        protected override void WndProc(ref Message m){
            if(m.Msg==0x7f){
                m.Result=m.WParam==new IntPtr(1)?AppIcons.Large.Handle:AppIcons.Small.Handle;
                return;
            }
            base.WndProc(ref m);
        }
        protected override void OnHandleCreated(EventArgs e){
            base.OnHandleCreated(e);
            // Borderless forms also need both sizes for the taskbar and Alt+Tab.
            SendMessage(Handle,0x80,IntPtr.Zero,AppIcons.Small.Handle);
            SendMessage(Handle,0x80,new IntPtr(1),AppIcons.Large.Handle);
        }
    }
    class Notice:WidgetForm {protected override bool ShowWithoutActivation {get{return true;}}}
    static long snoozeUntil, snoozeOrigin;
    static void ShowNotice(long time,bool test,bool early=false) {
        bool alarm=Musical() && !early;
        if(!test && snoozeUntil!=0){snoozeUntil=0;SaveState();}
        if(popup!=null && !popup.IsDisposed) popup.Close();
        popup=new Notice {Text=test?T("Codex 提醒预览","Codex reminder preview"):T("Codex 用量提醒","Codex usage reminder"),TopMost=true,ShowInTaskbar=false,
            FormBorderStyle=FormBorderStyle.FixedToolWindow,StartPosition=FormStartPosition.Manual,
            ClientSize=new Size(380,153),BackColor=Color.White,Font=new Font(UiFont,14,GraphicsUnit.Pixel)};
        popup.Controls.Add(new Label {Text=early?T("检测到五小时额度提前重置","Early reset detected"):T("五小时额度已到重置时间","5-hour reset time reached"),AutoSize=true,Location=new Point(18,14),
            Font=new Font(UiFont,19,FontStyle.Bold,GraphicsUnit.Pixel),ForeColor=Color.FromArgb(12,105,83)});
        popup.Controls.Add(new Label {Text=(test?T("示例","Preview"):early?T("检测时间","Detected"):T("预计重置","Expected"))+"   "+Local(time)+T("   ·   以 Codex 显示为准","  ·  Check Codex"),AutoSize=true,Location=new Point(19,78)});
        popup.Controls.Add(new Label {Text=test?T("这是试听示例，当前额度没有变化。","Preview only. Your usage is unchanged."):T("可以继续使用 Codex 了。","You can try using Codex again."),AutoSize=true,Location=new Point(19,49),ForeColor=Color.FromArgb(34,45,53)});
        var ok=new Button {Text=T("知道了","Got it"),Location=new Point(266,108),Size=new Size(94,32)};
        popup.FormClosed+=delegate {StopAlert();};
        if(alarm){
            ok.Text=T("停止","Stop");

            if(!test){
                var later=new Button {Text=T("5 分钟后再响","Snooze 5 min"),Location=new Point(116,108),Size=new Size(142,32)};
                later.Click+=delegate {
                    snoozeUntil=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+300;
                    snoozeOrigin=time;SaveState();
                    popup.Close();
                };
                popup.Controls.Add(later);
            }
        }
        ok.Click+=delegate {popup.Close();};
        popup.Controls.Add(ok);
        var area=Screen.PrimaryScreen.WorkingArea;
        popup.Location=new Point(area.Right-popup.Width-16,area.Bottom-popup.Height-16);
        popup.Show();
        if(!early){
            Ring(alarm && !test);
            if(toneIndex==6 && !test)RepeatUntilClosed(popup);
        }
    }
    static bool Due(long now,long t,long last) {return t>0 && t>last && now>=t;}
    static long Number(string[] parts,int index,long min,long max,long fallback=0){
        long n;return index<parts.Length && long.TryParse(parts[index],out n) && n>=min && n<=max?n:fallback;
    }
    static void LoadState(){
        try{
            if(!File.Exists(state))return;
            var parts=File.ReadAllText(state).Split(' ');
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            pending=Number(parts,0,0,now+18120);
            sent=Number(parts,1,0,now);
            used=Number(parts,2,0,100,-1);
            snoozeUntil=Number(parts,3,0,now+300);
            snoozeOrigin=Number(parts,4,0,now);
            if(snoozeOrigin==0)snoozeUntil=0;
            if(used<0)pending=0;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void SaveState(){
        try{
            string tmp=state+".tmp";
            File.WriteAllText(tmp,pending+" "+sent+" "+used+" "+snoozeUntil+" "+snoozeOrigin);
            if(File.Exists(state))File.Replace(tmp,state,null);else File.Move(tmp,state);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void Check() {
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        long old=pending, previous=sent, before=used;
        bool failed=liveFailed && !paused;
        if(incoming!=null){ApplyEntry(incoming,true);incoming=null;}
        long due=paused || awaitingAccount?0:Due(now,pending,sent)?pending:(Due(now,old,sent)?old:0);
        if(due>0){ShowNotice(due,false);sent=due;nextPoll=0;}
        if(!failed && Early(now,old,pending,before,used)) ShowNotice(now,false,true);
        if(old!=pending || before!=used || previous!=sent || !File.Exists(state))
            SaveState();
        status.Text=paused?reason:!Stale() && pending>now?T("预计重置 ","Reset ")+Local(pending)+percent:T("等待新一轮用量记录","Waiting for usage data");
        unavailable=failed; UpdatePanel(); if(details!=null && !details.IsDisposed)details.PaintLayer(); if(failed) status.Text+=T("（在线查询失败）"," (offline)");
        string summary=T("Codex 五小时额度\n","Codex 5h\n")+status.Text;
        tray.Text=summary.Length>63?summary.Substring(0,63):summary;
    }
    static Window week;
    static UsageView details;
    const int DW=364,DH=278;
    static bool DarkDetails(){
        try{return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;}
        catch(Exception){return false;}
    }
    static Color Tone(int v){return Color.FromArgb(v,v,v);}
    class UsageView:WidgetForm {
        bool dark=DarkDetails();
        float scale;
        int hover;
        readonly ToolTip actions=new ToolTip{InitialDelay=350,ReshowDelay=100};
        Point drag;
        bool moving;
        public UsageView(){
            Text=T("Codex 用量详情","Codex usage details");DoubleBuffered=true;
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
            ClientSize=new Size((int)Math.Round(DW*scale),(int)Math.Round(DH*scale));
            BackColor=Tone(dark?33:255);

            AddAction(2,T("关闭","Close"),delegate{Close();});
            AddAction(1,T("立即刷新","Refresh now"),delegate{Poll(true);});
        }
        void AddAction(int id,string title,EventHandler action){
            var button=new Button{AccessibleName=title,FlatStyle=FlatStyle.Flat,TabStop=true,Cursor=Cursors.Hand,
                Bounds=Rectangle.Round(new RectangleF((id==1?284:318)*scale,13*scale,30*scale,30*scale))};
            button.FlatAppearance.BorderSize=0;
            button.FlatAppearance.MouseOverBackColor=button.FlatAppearance.MouseDownBackColor=BackColor;
            button.MouseEnter+=delegate{hover=id;PaintLayer();};
            button.MouseLeave+=delegate{hover=0;PaintLayer();};
            actions.SetToolTip(button,title);
            button.Click+=action;Controls.Add(button);
        }
        protected override void Dispose(bool disposing){
            if(disposing)actions.Dispose();
            base.Dispose(disposing);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape){Close();return true;}
            if(key==Keys.F5 || key==(Keys.Control|Keys.R)){Poll(true);return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);if(e.Button==MouseButtons.Left){drag=e.Location;moving=true;Capture=true;}
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);
            if(moving && e.Button==MouseButtons.Left)Location=new Point(Left+e.X-drag.X,Top+e.Y-drag.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e){moving=false;Capture=false;base.OnMouseUp(e);}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x80000;return p;}}
        protected override void OnVisibleChanged(EventArgs e){
            base.OnVisibleChanged(e);if(Visible)PaintLayer();
        }
        public void PaintLayer(){
            if(!Visible || !IsHandleCreated || Disposing || WindowState==FormWindowState.Minimized)return;
            using(var bmp=RenderDetails(scale,dark,hover))Badge.Present(this,bmp);
        }
    }
    // Keep fractional coverage in the window alpha channel. A Win32 region would
    // clip these pixels to a hard staircase even when the drawing is antialiased.
    static Bitmap RenderDetails(float scale,bool dark,int hover){
        int w=(int)Math.Round(DW*scale),h=(int)Math.Round(DH*scale);
        var bmp=new Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        int bg=dark?33:255,edge=dark?74:213;
        using(var g=Graphics.FromImage(bmp))
        using(var paper=new SolidBrush(Tone(bg))){
            g.Clear(Tone(edge));
            g.FillRectangle(paper,1,1,w-2,h-2);
            DrawDetails(g,scale,dark,hover);
        }
        int r=(int)Math.Round(16*scale);
        for(int y=0;y<r;y++)for(int x=0;x<r;x++){
            double dx=r-x-.5,dy=r-y-.5;
            double coverage=r+.5-Math.Sqrt(dx*dx+dy*dy);
            if(coverage>=2)continue;
            int alpha=(int)Math.Round(255*Math.Max(0,Math.Min(1,coverage)));
            int gray=(int)Math.Round(edge+(bg-edge)*Math.Max(0,coverage-1));
            Color c=Color.FromArgb(alpha,gray,gray,gray);
            bmp.SetPixel(x,y,c);bmp.SetPixel(w-1-x,y,c);
            bmp.SetPixel(x,h-1-y,c);bmp.SetPixel(w-1-x,h-1-y,c);
        }
        return bmp;
    }
    static System.Drawing.Drawing2D.GraphicsPath Round(float x,float y,float w,float h,float r){
        var p=new System.Drawing.Drawing2D.GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void ActionIcon(Graphics g,int id,bool dark,bool active){
        if(active)using(var b=new SolidBrush(Tone(dark?58:241)))g.FillEllipse(b,0,0,30,30);
        using(var p=new Pen(Tone(dark?225:67),1.55f)){
            p.StartCap=p.EndCap=System.Drawing.Drawing2D.LineCap.Round;
            if(id==2){g.DrawLine(p,10,10,20,20);g.DrawLine(p,20,10,10,20);}
            else{g.DrawArc(p,8.5f,8.5f,13,13,6,316);g.DrawLines(p,new[]{new Point(21,7),new Point(21,12),new Point(16,12)});}
        }
    }
    static string ResetLabel(long end){
        DateTime dt=DateTimeOffset.FromUnixTimeSeconds(end).LocalDateTime;
        int days=(dt.Date-DateTime.Today).Days;
        string day=days==0?T("今天","today"):days==1?T("明天","tomorrow"):dt.ToString(T("M月d日","MMM d"),CultureInfo.InvariantCulture);
        return day+" "+dt.ToString("HH:mm",CultureInfo.InvariantCulture)+T(" 重置","");
    }
    static void DrawDetails(Graphics g,float scale,bool dark,int hover){
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        Color fg=Tone(dark?242:30),sub=Tone(dark?178:104);
        using(var rule=new Pen(Tone(dark?59:232)))
        using(var head=new Font(UiFont,16,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var label=new Font(UiFont,14,FontStyle.Regular,GraphicsUnit.Pixel))
        using(var number=new Font("Segoe UI",18,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var small=new Font(UiFont,12,GraphicsUnit.Pixel))
        using(var primary=new SolidBrush(fg))
        using(var muted=new SolidBrush(sub))
        using(var right=new StringFormat{Alignment=StringAlignment.Far,FormatFlags=StringFormatFlags.NoWrap})
        using(var track=new SolidBrush(Tone(dark?66:236))){

            g.DrawString(T("用量详情","Usage details"),head,primary,19,16);
            for(int i=1;i<=2;i++){var s=g.Save();g.TranslateTransform(i==1?284:318,13);ActionIcon(g,i,dark,hover==i);g.Restore(s);}
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            for(int i=0;i<2;i++){
                int y=61+i*84;
                long end=i==0?pending:week==null?0:week.resets_at;
                double amount=i==0?used:week==null?-1:week.used_percent;
                bool valid=end>now && amount>=0 && amount<=100 && !Stale() && !paused;
                g.DrawString(i==0?T("五小时额度","5-hour limit"):T("每周额度","Weekly limit"),label,primary,19,y);
                string pct=valid?(100-amount).ToString("0.#")+"%":"—";
                g.DrawString(pct,number,primary,345,y-3,right);
                float width=g.MeasureString(pct,number).Width;
                if(valid)g.DrawString(T("剩余","Remaining"),small,muted,344-width,y+3,right);
                using(var rail=Round(22,y+30,320,6,3)){
                    g.FillPath(track,rail);
                    if(valid && amount<100){
                        float w=320*(float)(100-amount)/100;
                        using(var fill=Round(22,y+30,w,6,Math.Min(3f,w/2)))g.FillPath(primary,fill);
                    }
                }
                if(valid){
                    g.DrawString(T("已用 ","Used ")+amount.ToString("0.#")+"%",small,muted,20,y+45);
                    g.DrawString(T("","Resets ")+ResetLabel(end),small,muted,344,y+45,right);
                }else g.DrawString(paused?reason:checking?T("正在查询…","Checking…"):liveFailed?T("暂时无法获取额度","Usage unavailable"):end>0 && end<=now?T("等待重置后的用量","Waiting for new usage"):T("暂无用量数据","No usage data"),small,muted,20,y+45);
            }
            g.DrawLine(rule,22,228,342,228);
            bool ok=!paused && !liveFailed && !Stale();
            using(var dot=new SolidBrush(ok?Color.FromArgb(22,163,118):sub))g.FillEllipse(dot,22,250,7,7);
            string stamp=latest.LocalDateTime.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            g.DrawString(paused?reason:checking?T("正在刷新…","Refreshing…"):liveFailed?T("连接失败，正在重试","Offline · Retrying"):ok?T("更新于 ","Updated ")+stamp:T("等待更新","Waiting for update"),small,muted,34,245);
            g.DrawString(paused?T("已暂停","Paused"):T("每分钟自动刷新","Refreshes every minute"),small,muted,344,245,right);
        }
    }

    static void OpenDetails(){
        Check();Poll(true);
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
            using(var bmp=Render(Width,Height))Present(this,bmp);
        }
        public static void Present(Form target,Bitmap bmp){
                IntPtr dc=CreateCompatibleDC(IntPtr.Zero), h=bmp.GetHbitmap(Color.FromArgb(0)),old=SelectObject(dc,h);
                try{
                    var p=target.Location;var size=bmp.Size;var zero=Point.Empty;int blend=0x01ff0000;
                    if(!UpdateLayeredWindow(target.Handle,IntPtr.Zero,ref p,ref size,dc,ref zero,0,ref blend,2))
                        throw new System.ComponentModel.Win32Exception();
                }finally{SelectObject(dc,old);DeleteObject(h);DeleteDC(dc);}
        }
    }
    static byte[] Chimes(int tone=0) {
        const int rate=24000;
        int cycle=tone==6?rate:rate/2,n=cycle*3;
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
            w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+n*2);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);
            w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));w.Write(n*2);
            for(int i=0;i<n;i++){
                double t=(i%cycle)/(double)rate;
                if(tone==6){
                    double env=Math.Max(0,Math.Min(1,Math.Min(t/.025,(.72-t)/.09)));
                    double phase=2*Math.PI*(740*t+420*t*t);
                    double signal=.76*Math.Sin(phase)+.18*Math.Sin(2*phase)+.06*Math.Sin(3*phase);
                    w.Write((short)(27800*env*signal));
                    continue;
                }
                double v=t>=.32?0:Math.Min(1,t*160)*Math.Exp(-8*t)*Math.Min(1,(.32-t)*60);
                double a=2*Math.PI*t;
                double x=Math.Sin(880*a);
                if(tone==1)x=Math.Sin(a*530-9*Math.Exp(-36*t))*Math.Exp(-3*t);
                if(tone==2)x=(Math.Sin(620*a)+.58*Math.Sin(997*a)+.24*Math.Sin(1690*a))*Math.Exp(-22*t);
                if(tone==3)x=.70*Math.Sin(1230*a)+.28*Math.Sin(2608*a)*Math.Exp(-5*t)+.18*Math.Sin(3912*a)*Math.Exp(-9*t);
                w.Write((short)(15000*v*x));
            }
            return m.ToArray();
        }
    }
    static readonly string soundFile=Path.Combine(folder,"sound.txt");
    static readonly string[] sounds={T("经典提示","Classic"),T("柔和水滴","Water drop"),T("木鱼","Wood block"),T("玻璃铃","Glass bell"),T("自定义","Custom"),T("静音（仅弹窗）","Silent (popup only)"),T("醒目提醒","Attention"),T("晨光闹钟","Morning light"),T("卡农 · 轻柔","Canon · Soft"),T("卡农 · 摇滚","Canon · Rock"),T("致爱丽丝","Für Elise")};
    static readonly string[] music={"Morning.wav","Canon.wav","CanonRock.wav","Elise.wav"};
    static volatile bool customPlaying;
    static bool Musical(){return toneIndex>=7 || toneIndex==4;}
    static int toneIndex;
    static string custom="";
    static int generation;
    static readonly object audioLock=new object();
    [System.Runtime.InteropServices.DllImport("winmm.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int mciSendString(string command,StringBuilder reply,int capacity,IntPtr callback);
    static bool Mci(string command){return mciSendString(command,null,0,IntPtr.Zero)==0;}
    static bool CustomAudio(string path,bool play,int ticket,bool loop=false){
        if(string.IsNullOrEmpty(path) || path.Contains("\"") || !Path.IsPathRooted(path) || path.StartsWith(@"\\") || !File.Exists(path))return false;
        string ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext!=".wav" && ext!=".mp3")return false;
        string alias="rem"+Guid.NewGuid().ToString("N").Substring(0,10);
        string type=ext==".wav"?"waveaudio":"mpegvideo";
        if(!Mci("open \""+path+"\" type "+type+" alias "+alias))return false;
        try{
            var output=new StringBuilder(64);
            int ms;
            if(!Mci("set "+alias+" time format milliseconds") ||
               mciSendString("status "+alias+" length",output,64,IntPtr.Zero)!=0 ||
               !int.TryParse(output.ToString(),out ms) || ms<1)return false;
            if(!play)return true;
            customPlaying=true;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            try{
                do{
                    if(ticket!=generation)return true;
                    if(!Mci("play "+alias+" from 0"))return false;
                    do{
                        System.Threading.Thread.Sleep(100);
                        if(ticket!=generation || watch.ElapsedMilliseconds>=(loop?300000:12000))return true;
                        output.Clear();
                        if(mciSendString("status "+alias+" mode",output,64,IntPtr.Zero)!=0)return false;
                    }while(output.ToString()!="stopped");
                }while(loop);
                return true;
            }finally{customPlaying=false;Mci("stop "+alias);}
        }finally{Mci("close "+alias);}
    }
    static Timer repeatTimer;
    static volatile System.Media.SoundPlayer activeAlert;
    static void StopAlert(){
        if(repeatTimer!=null){repeatTimer.Stop();repeatTimer.Dispose();repeatTimer=null;}
        System.Threading.Interlocked.Increment(ref generation);
        var playing=activeAlert;
        if(playing!=null)try{playing.Stop();}catch(ObjectDisposedException){}
    }
    static void RepeatUntilClosed(Form notice){
        int groups=1;
        repeatTimer=new Timer{Interval=15000};
        repeatTimer.Tick+=delegate {
            if(notice.IsDisposed || !notice.Visible || toneIndex!=6){StopAlert();return;}
            Ring();
            if(++groups==3)repeatTimer.Stop();
        };

        repeatTimer.Start();
    }
    static void Ring(bool loop=false){
        int ticket=System.Threading.Interlocked.Increment(ref generation);
        int selected=toneIndex;string path=custom;
        if(selected==5)return;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate {
            lock(audioLock){
                if(ticket!=generation)return;
                try{
                    if(selected>=7){
                        using(var stream=typeof(Reminder).Assembly.GetManifestResourceStream(music[selected-7]))
                        using(var player=new System.Media.SoundPlayer(stream)){
                            player.Load();
                            activeAlert=player;
                            try{
                                if(ticket!=generation)return;
                                if(loop)player.PlayLooping();else player.Play();
                                int ms=loop?300000:12000;
                                for(int j=0;j<ms && generation==ticket;j+=100)System.Threading.Thread.Sleep(100);
                                player.Stop();
                            }finally{activeAlert=null;}
                        }
                        return;
                    }
                    if(selected==4 && CustomAudio(path,true,ticket,loop))return;
                    using(var stream=new MemoryStream(Chimes(selected)))
                    using(var player=new System.Media.SoundPlayer(stream)){
                        activeAlert=player;
                        try{if(ticket==generation){player.Play();for(int j=0;j<(selected==6?3000:1500) && ticket==generation;j+=50)System.Threading.Thread.Sleep(50);player.Stop();}}finally{activeAlert=null;}
                    }
                }catch(Exception){
                    for(int i=0;i<3 && ticket==generation;i++){System.Media.SystemSounds.Asterisk.Play();System.Threading.Thread.Sleep(1000);}
                }
            }
        });
    }
    static void LoadSound(){
        toneIndex=7;custom="";
        try{
            if(!File.Exists(soundFile))return;
            string[] lines=File.ReadAllLines(soundFile);int num;
            if(lines.Length>1 && lines[1].IndexOfAny(Path.GetInvalidPathChars())<0)custom=lines[1];
            if(lines.Length>0 && int.TryParse(lines[0],out num) && num>=0 && num<sounds.Length)toneIndex=num;
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static void SelectSound(int index,string path){
        try{
            File.WriteAllLines(soundFile,new string[]{index.ToString(),path});
            snoozeUntil=0;SaveState();StopAlert();toneIndex=index;custom=path;Ring();
        }catch(Exception){MessageBox.Show(T("无法保存声音设置。","Could not save sound settings."));}
    }
    static void ChooseFile(){
        using(var d=new OpenFileDialog()){
            d.Title=T("导入闹铃 · WAV 或 MP3","Import alarm · WAV or MP3");
            d.Filter=T("音频文件","Audio files")+" (*.wav;*.mp3)|*.wav;*.mp3";
            d.RestoreDirectory=true;
            if(d.ShowDialog()!=DialogResult.OK)return;
            if(!CustomAudio(d.FileName,false,0)){
                MessageBox.Show(T("无法打开这段音频，请选用本地 PCM WAV 或 MP3 文件。","Cannot open this audio. Choose a local PCM WAV or MP3 file."));return;
            }
            SelectSound(4,d.FileName);
        }
    }
    static void AddSoundMenu(ContextMenuStrip menu){
        LoadSound();
        var root=new ToolStripMenuItem();
        var options=new ToolStripMenuItem[sounds.Length];
        var classics=new ToolStripMenuItem(T("古典与改编","Classical & arrangements"));
        for(int i=0;i<sounds.Length;i++){
            int id=i;
            var item=new ToolStripMenuItem(sounds[i]);
            item.Click+=delegate {if(id==4 && !File.Exists(custom))ChooseFile();else SelectSound(id,custom);};
            options[i]=item;
            if(i==4)root.DropDownItems.Add(new ToolStripSeparator());
            if(i>=8)classics.DropDownItems.Add(item);
            else if(i>=6)root.DropDownItems.Insert(0,item);
            else root.DropDownItems.Add(item);
            if(i==4)root.DropDownItems.Add(T("导入本地闹铃…","Import local alarm…"),null,delegate{ChooseFile();});
        }
        root.DropDownItems.Add(new ToolStripSeparator());
        root.DropDownItems.Insert(1,classics);
        var preview=root.DropDownItems.Add(T("试听当前声音（三声）","Preview three chimes"),null,delegate{Ring();});
        var stop=root.DropDownItems.Add(T("停止播放","Stop playback"),null,delegate {StopAlert();});
        menu.Items.Add(root);
        var cancel=menu.Items.Add(T("取消稍后提醒","Cancel snooze"),null,delegate {snoozeUntil=0;SaveState();});
        menu.Opening+=delegate {
            bool missing=toneIndex==4 && !File.Exists(custom);
            root.Text=T("提醒声音  ·  ","Alert sound  ·  ")+(missing?T("文件缺失，使用经典提示","Missing file, using Classic"):sounds[toneIndex]);
            for(int i=0;i<options.Length;i++)options[i].Checked=toneIndex==i;
            options[4].Visible=!string.IsNullOrEmpty(custom);
            options[4].Text=sounds[4]+"  "+Path.GetFileName(custom).Replace("&","&&");
            options[6].Text=T("醒目提醒（间隔 15 秒，最多 3 轮）","Attention (15s apart, up to 3 rounds)");
            options[7].Text=T("晨光闹钟 · 渐响","Morning light · Fade in");
            preview.Text=Musical()?T("试听闹铃（最多 12 秒）","Preview alarm (up to 12s)"):T("试听当前声音（三声）","Preview three chimes");
            stop.Visible=activeAlert!=null || customPlaying;
            cancel.Visible=snoozeUntil>0;
            preview.Enabled=toneIndex!=5;
        };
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
        bool active=left>0 && used>=0 && !Stale();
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
    // Standalone offline tests use isolated state and never play an alarm.
    static int SelfTest(){
        string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        Directory.CreateDirectory(tmp);state=Path.Combine(tmp,"test.txt");accountFile=Path.Combine(tmp,"account.txt");
        try{
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            pending=now+4500;sent=now-10;used=100;snoozeOrigin=sent;snoozeUntil=now+300;
            SaveState();pending=sent=used=snoozeOrigin=snoozeUntil=0;LoadState();
            if(pending!=now+4500 || used!=100 || snoozeUntil!=now+300 || snoozeOrigin!=now-10)return 11;
            snoozeUntil=0;SaveState();LoadState();if(snoozeUntil!=0)return 12;
            File.WriteAllText(state,"99999999999999 -2 102 -5 broken");
            LoadState();if(pending!=0 || sent!=0 || used!=-1 || snoozeUntil!=0)return 13;
            if(Due(now,now+1,0) || !Due(now,now,0) || Due(now,now,now) || Due(now,0,0))return 14;
            if(!Early(now,now+500,now+18000,98,1) || Early(now,now+500,now+501,98,1))return 15;
            foreach(int n in new int[]{0,100}){
                string sample="{\"primary\":{\"window_minutes\":300,\"used_percent\":"+n+",\"resets_at\":"+(now+1800)+"}}";
                var item=ReadWindow(sample,"primary",300);
                if(item==null || item.used_percent!=n || ReadWindow(sample,"primary",10080)!=null)return 16;
            }
            if(ReadWindow("{\"primary\":null}","primary",300)!=null)return 17;
            foreach(int n in new int[]{0,1,2,3,6}){
                var b=Chimes(n);int bursts=0;bool on=false;
                for(int p=44;p<b.Length;p+=480){
                    bool loud=false;
                    for(int j=p;j<p+480;j+=2)if(Math.Abs((int)BitConverter.ToInt16(b,j))>100)loud=true;
                    if(loud && !on)bursts++;on=loud;
                }
                if(bursts!=3)return 18;
            }
            var a=new Entry{identity=Identity("test@example.org","demo"),primary=new Window{resets_at=now+500},timestamp=DateTimeOffset.UtcNow};
            HandleAccount(a);
            if(paused || incoming!=a || lastAccount!=a.identity)return 19;
            lastAccount="";LoadLastAccount();if(lastAccount!=a.identity)return 20;
            ApplyEntry(a,true);SaveState();
            HandleAccount(null);
            if(!liveFailed || pending!=now+500 || incoming!=null)return 21;
            snoozeOrigin=sent=now-5;snoozeUntil=now+240;week=new Window();
            var otherAccount=new Entry{identity=Identity("other@example.org","demo"),label="B",primary=new Window{resets_at=now+500,used_percent=44},timestamp=DateTimeOffset.UtcNow};
            FollowAccount(otherAccount);HandleAccount(null);
            if(paused || pending!=0 || week!=null || lastAccount!=otherAccount.identity || snoozeUntil!=0 || sent!=0 || used!=-1 || accountLabel!="B")return 22;
            LoadState();if(pending!=0 || snoozeUntil!=0)return 23;
            HandleAccount(otherAccount);
            if(liveFailed || incoming!=otherAccount)return 24;
            ApplyEntry(otherAccount,true);SaveState();HandleAccount(new Entry{identity=""});
            if(!paused || incoming!=null || pending!=0 || lastAccount!="" || accountLabel!="")return 25;
            HandleAccount(a);
            if(paused || liveFailed || pending!=0 || incoming!=a || lastAccount!=a.identity)return 26;
            return 0;
        }finally{
            File.Delete(accountFile);File.Delete(state);File.Delete(state+".tmp");Directory.Delete(tmp);
        }
    }
    // Background checks read metadata only. Only the Update now button starts a download.
    const string repoPath="CiChen0929/CodexResetReminder";
    static readonly Version currentVersion=typeof(Reminder).Assembly.GetName().Version;
    static string updateFile=Path.Combine(folder,"updates.txt");
    static bool autoUpdates=true,updateBusy;
    static long nextUpdate;
    static long lastSuccess;
    static string available="";
    static string skipped="";
    static ToolStripMenuItem updateNow;
    static Form updateDialog;
    [System.Runtime.Serialization.DataContract]
    class ReleaseInfo {
        [System.Runtime.Serialization.DataMember] public ReleaseAsset[] assets {get;set;}
        [System.Runtime.Serialization.DataMember(IsRequired=true)] public string tag_name;
        [System.Runtime.Serialization.DataMember(IsRequired=true)] public bool draft;
        [System.Runtime.Serialization.DataMember(IsRequired=true)] public bool prerelease;
        [System.Runtime.Serialization.DataMember] public string body {get;set;}
        public Version VersionNumber(){
            string tag=tag_name??"";
            if(draft || prerelease || tag.Length>40 || !System.Text.RegularExpressions.Regex.IsMatch(tag,@"\Av?[0-9]+\.[0-9]+\.[0-9]+\z"))return null;
            Version v;
            if(!Version.TryParse(tag.TrimStart('v'),out v))return null;
            return new Version(v.Major,v.Minor,v.Build,0);
        }
    }
    static ReleaseInfo ReadRelease(Stream stream){
        var json=new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(ReleaseInfo));
        var info=json.ReadObject(stream) as ReleaseInfo;
        if(info==null || info.VersionNumber()==null)throw new InvalidDataException();
        return info;
    }
    static ReleaseInfo LatestRelease(){
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("https://api.github.com/repos/"+repoPath+"/releases/latest");
        req.UserAgent="CodexResetReminder/"+currentVersion.ToString(3);
        req.Accept="application/vnd.github+json";
        req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        using(var response=(System.Net.HttpWebResponse)req.GetResponse()){
            if(response.StatusCode!=System.Net.HttpStatusCode.OK)throw new InvalidDataException();
            using(var stream=response.GetResponseStream())return ReadRelease(stream);
        }
    }
    [System.Runtime.Serialization.DataContract]
    class ReleaseAsset {
        [System.Runtime.Serialization.DataMember] public string name {get;set;}
        [System.Runtime.Serialization.DataMember] public string digest {get;set;}
        [System.Runtime.Serialization.DataMember] public long size {get;set;}
        [System.Runtime.Serialization.DataMember] public string browser_download_url {get;set;}
    }
    const string assetName="CodexResetReminder.exe";
    const string stagePrefix=".codex-update-";
    static string AssetUrl(string tag){
        return "https://github.com/"+repoPath+"/releases/download/"+tag+"/"+assetName;
    }
    static ReleaseAsset GetAsset(ReleaseInfo info){
        if(info.VersionNumber()==null || info.assets==null)return null;
        return info.assets.FirstOrDefault(a=>a!=null && a.name==assetName && a.size>0 && a.size<=64*1024*1024 &&
            a.browser_download_url==AssetUrl(info.tag_name) && System.Text.RegularExpressions.Regex.IsMatch(a.digest??"",@"\Asha256:[a-fA-F0-9]{64}\z"));
    }
    static string FileDigest(string path){
        using(var stream=File.OpenRead(path))
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static void VerifyPackage(string path,Version expected,string hash){
        if(expected==null || !String.Equals(FileDigest(path),hash,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var assembly=System.Reflection.AssemblyName.GetAssemblyName(path);
        if(assembly.Name!="CodexResetReminder" || assembly.Version!=expected)throw new InvalidDataException();
    }
    static bool AssetHost(Uri url){
        return url.Scheme=="https" && url.IsDefaultPort && url.UserInfo=="" &&
            (url.Host=="github.com" || url.Host=="release-assets.githubusercontent.com" || url.Host=="objects.githubusercontent.com");
    }
    static void DownloadRelease(ReleaseInfo info,string file,System.ComponentModel.BackgroundWorker worker){
        var asset=GetAsset(info);
        if(asset==null)throw new InvalidDataException();
        var url=new Uri(asset.browser_download_url);
        for(int n=0;n<5 && AssetHost(url);n++){
            var req=(System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
            req.UserAgent="CodexResetReminder/"+currentVersion.ToString(3);
            req.AllowAutoRedirect=false;req.Timeout=15000;req.ReadWriteTimeout=15000;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var res=(System.Net.HttpWebResponse)req.GetResponse()){
                if((int)res.StatusCode>=300 && (int)res.StatusCode<400){
                    url=new Uri(url,res.Headers["Location"]);continue;
                }
                if(res.StatusCode!=System.Net.HttpStatusCode.OK || (res.ContentLength>=0 && res.ContentLength!=asset.size))
                    throw new InvalidDataException();
                using(var input=res.GetResponseStream())
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    byte[] bytes=new byte[65536];int count,prior=-1;long total=0;
                    while((count=input.Read(bytes,0,bytes.Length))>0){
                        if(worker!=null && worker.CancellationPending)throw new OperationCanceledException();
                        total+=count;
                        if(total>asset.size)throw new InvalidDataException();
                        output.Write(bytes,0,count);
                        int pct=(int)(100*total/asset.size);
                        if(worker!=null && pct!=prior){worker.ReportProgress(pct);prior=pct;}
                    }
                    if(total!=asset.size)throw new InvalidDataException();
                }
                VerifyPackage(file,info.VersionNumber(),asset.digest.Substring(7));
                return;
            }
        }
        throw new InvalidDataException();
    }
    static string StagePath(string id){
        Guid guid;
        if(!Guid.TryParseExact(id,"N",out guid))throw new InvalidDataException();
        return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),stagePrefix+id);
    }
    static void CleanStage(string dir,bool success){
        try{
            if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            foreach(string f in new[]{"new.bin","helper.exe"})File.Delete(Path.Combine(dir,f));
            if(success)File.Delete(Path.Combine(dir,"previous.bak"));
            Directory.Delete(dir,false);
        }catch(Exception){}
    }
    static System.Diagnostics.Process LaunchWidget(string exe,string args){
        return System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,args){
            UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
    }
    static string SignalName(string id){return @"Local\CodexResetUpdate-"+id;}
    // The helper is a copy of this executable in a unique sibling directory.
    // Derive the destination from the running parent, never from a supplied path.
    static void StartHelper(string id,ReleaseInfo info){
        string helper=Path.Combine(StagePath(id),"helper.exe");
        File.Copy(Application.ExecutablePath,helper);
        using(var parent=System.Diagnostics.Process.GetCurrentProcess())
        using(var ready=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,SignalName(id)))
        using(var process=LaunchWidget(helper,"--apply-update "+parent.Id+" "+id+" "+info.VersionNumber().ToString()+" "+GetAsset(info).digest.Substring(7))){
            if(!ready.WaitOne(10000) || process.HasExited)throw new IOException();
        }
    }
    static int ApplyUpdate(string[] args){
        string dir=Path.GetDirectoryName(Application.ExecutablePath),exe=null;
        string backup=Path.Combine(dir,"previous.bak"),package=Path.Combine(dir,"new.bin");
        string id=args[2];bool exited=false,replaced=false;
        try{
            Guid guid;Version version;
            if(!Guid.TryParseExact(id,"N",out guid) || Path.GetFileName(dir)!=stagePrefix+id ||
               !Version.TryParse(args[3],out version) || version<=currentVersion)return 61;
            using(var parent=System.Diagnostics.Process.GetProcessById(int.Parse(args[1])))
            using(var ready=System.Threading.EventWaitHandle.OpenExisting(SignalName(id))){
                exe=parent.MainModule.FileName;
                if(!String.Equals(Path.GetDirectoryName(exe),Directory.GetParent(dir).FullName,StringComparison.OrdinalIgnoreCase) ||
                   FileDigest(exe)!=FileDigest(Application.ExecutablePath))return 62;
                VerifyPackage(package,version,args[4]);
                ready.Set();
                if(!parent.WaitForExit(30000))return 63;
                exited=true;
            }
            VerifyPackage(package,version,args[4]);
            using(var started=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,SignalName(id)+"-started")){
                for(int attempt=0;;attempt++){
                    try{File.Replace(package,exe,backup);replaced=true;break;}
                    catch(IOException){if(attempt>=15 || File.Exists(backup))throw;System.Threading.Thread.Sleep(200);}
                }
                VerifyPackage(exe,version,args[4]);
                using(var child=LaunchWidget(exe,"--updated "+id)){
                    for(int i=0;i<120;i++){
                        if(started.WaitOne(250) && !child.HasExited)return 0;
                        if(child.HasExited)break;
                    }
                    if(!child.HasExited){child.Kill();child.WaitForExit(5000);}
                }
                throw new IOException();
            }
        }catch(Exception){
            if(!exited)return 64;
            try{
                if(replaced || !File.Exists(exe)){
                    if(File.Exists(exe))File.Replace(backup,exe,null);else File.Move(backup,exe);
                }
                if(FileDigest(exe)!=FileDigest(Application.ExecutablePath))throw new IOException();
                using(var old=LaunchWidget(exe,"--restored "+id)){}
            }catch(Exception){
                MessageBox.Show(T("更新失败，请检查原程序和备份文件。\n","Update failed. Check the original program and backup.\n")+exe+"\n"+backup,"Codex Reset Reminder");
            }
            return 65;
        }
    }
    static void ReportStartup(string[] args){
        if(args.Length!=2 || (args[0]!="--updated" && args[0]!="--restored"))return;
        Guid guid;if(!Guid.TryParseExact(args[1],"N",out guid))return;
        bool success=args[0]=="--updated";
        if(success){
            try{using(var ready=System.Threading.EventWaitHandle.OpenExisting(SignalName(args[1])+"-started"))ready.Set();}
            catch(Exception){return;}
        }
        var cleanup=new Timer{Interval=2500};
        cleanup.Tick+=delegate{
            cleanup.Stop();cleanup.Dispose();CleanStage(StagePath(args[1]),success);
        };
        cleanup.Start();
        tray.ShowBalloonTip(5000,"Codex Reset Reminder",success?T("已更新至 v","Updated to v")+currentVersion.ToString(3):
            T("更新未完成，已恢复原版本。","Update failed. The previous version was restored."),success?ToolTipIcon.Info:ToolTipIcon.Warning);
    }
    static long UpdateTime(){return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}
    static void LoadUpdates(){
        try{
            if(!File.Exists(updateFile))return;
            string[] lines=File.ReadAllLines(updateFile);
            autoUpdates=lines.Length==0 || lines[0]!="off";
            long time;
            nextUpdate=lines.Length>1 && long.TryParse(lines[1],out time) && time<=UpdateTime()+86400?time:0;
            skipped=lines.Length>2?lines[2]:"";
            if(lines.Length>3 && long.TryParse(lines[3],out time) && time>0 && time<=UpdateTime())lastSuccess=time;
            if(lines.Length>4){
                Version cached=new ReleaseInfo{tag_name=lines[4]}.VersionNumber();
                if(cached!=null && cached>currentVersion)available=cached.ToString(3);
            }
        }catch(Exception){}
    }
    static bool SaveUpdates(){
        try{
            string tmp=updateFile+".tmp";
            File.WriteAllLines(tmp,new[]{autoUpdates?"on":"off",nextUpdate.ToString(),skipped,lastSuccess.ToString(),available});
            if(File.Exists(updateFile))File.Replace(tmp,updateFile,null);else File.Move(tmp,updateFile);
            return true;
        }catch(Exception){return false;}
    }
    static bool OfferUpdate(Version version,bool manual){
        return version>currentVersion && (manual || (autoUpdates && skipped!=version.ToString(3)));
    }
    static string LocalNotes(string raw){
        string text=(raw??"").Replace("\r\n","\n").Trim();
        int split=text.IndexOf("\n### English\n",StringComparison.OrdinalIgnoreCase);
        if(text.StartsWith("### 中文\n",StringComparison.Ordinal) && split>7){
            text=chinese?text.Substring(7,split-7):text.Substring(split+"\n### English\n".Length);
            int install=text.IndexOf("\n**Windows ",StringComparison.Ordinal);
            if(install>0)text=text.Substring(0,install);
        }
        return text.Trim();
    }
    static void ShowRelease(ReleaseInfo info){
        var version=info.VersionNumber().ToString(3);
        var form=new Notice{Text=T("发现新版本","Update available")+" · Codex Reset Reminder",StartPosition=FormStartPosition.CenterScreen,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Tone(DarkDetails()?33:255),
            Font=new Font(UiFont,13,GraphicsUnit.Pixel),AutoScaleMode=AutoScaleMode.None};
        float scale;using(var g=Graphics.FromHwnd(IntPtr.Zero))scale=g.DpiX/96f;
        bool dark=form.BackColor.R<100;
        form.ForeColor=Tone(dark?240:32);
        form.ClientSize=new Size((int)(436*scale),(int)(314*scale));
        Func<int,int,int,int,Rectangle> rect=(x,y,w,h)=>Rectangle.Round(new RectangleF(x*scale,y*scale,w*scale,h*scale));
        form.Controls.Add(new Label{Text="Codex Reset Reminder   v"+currentVersion.ToString(3)+"  →  v"+version,
            Font=new Font(UiFont,16*scale,FontStyle.Bold,GraphicsUnit.Pixel),Bounds=rect(18,16,400,30)});
        string notes=LocalNotes(info.body);
        if(notes.Length==0)notes=T("请在 GitHub 发布页查看新版详情。","See GitHub for release details.");
        if(notes.Length>6000)notes=notes.Substring(0,6000)+"…";
        var body=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,
            BackColor=form.BackColor,ForeColor=form.ForeColor,Font=new Font(UiFont,13*scale,GraphicsUnit.Pixel),Bounds=rect(20,55,396,147),
            Text=notes.Replace("\r\n","\n").Replace("\n","\r\n"),TabStop=false};
        form.Controls.Add(body);
        var font=new Font(UiFont,12*scale,GraphicsUnit.Pixel);
        var message=new Label{Text=T("点击「立即更新」将下载、校验并重启悬浮窗，保留原有设置。","Update now downloads and verifies the release, then restarts the widget with your settings."),
            Font=font,Bounds=rect(18,215,404,40)};
        form.Controls.Add(message);
        Func<string,int,int,Button> add=(label,x,w)=>{
            var b=new Button{Text=label,Font=font,Bounds=rect(x,263,w,33),FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand};
            b.FlatAppearance.BorderColor=Tone(dark?85:215);form.Controls.Add(b);return b;
        };
        var later=add(T("稍后提醒","Later"),166,100);
        var skip=add(T("跳过此版本","Skip this version"),18,138);
        var open=add(T("立即更新","Update now"),276,142);
        open.BackColor=form.ForeColor;open.ForeColor=form.BackColor;open.FlatAppearance.BorderSize=0;
        form.CancelButton=later;form.ActiveControl=later;
        later.Click+=delegate{form.Close();};
        skip.Click+=delegate{
            skipped=version;
            if(!SaveUpdates())MessageBox.Show(T("未能保存跳过设置。","Could not save your preference."));
            form.Close();
        };
        System.ComponentModel.BackgroundWorker download=null;
        form.FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(download!=null && e.CloseReason==CloseReason.UserClosing){
                download.CancelAsync();e.Cancel=true;
                message.Text=T("正在取消…","Cancelling…");
            }
        };
        open.Click+=delegate{
            if(download!=null)return;
            if(GetAsset(info)==null || info.VersionNumber()<=currentVersion){
                message.Text=T("此版本缺少可验证的安装文件，未更改当前版本。","No verified release file is available. Nothing changed.");return;
            }
            string id=Guid.NewGuid().ToString("N"),dir=StagePath(id);
            var worker=new System.ComponentModel.BackgroundWorker{WorkerReportsProgress=true,WorkerSupportsCancellation=true};
            download=worker;
            open.Enabled=skip.Enabled=false;later.Text=T("取消","Cancel");
            message.Text=T("正在连接 GitHub…","Connecting to GitHub…");
            worker.DoWork+=delegate{
                Directory.CreateDirectory(dir);
                DownloadRelease(info,Path.Combine(dir,"new.bin"),worker);
            };
            worker.ProgressChanged+=delegate(object sender,System.ComponentModel.ProgressChangedEventArgs e){
                if(!form.IsDisposed && !worker.CancellationPending)
                    message.Text=e.ProgressPercentage==100?T("正在校验文件…","Verifying file…"):T("正在下载  ","Downloading  ")+e.ProgressPercentage+"%";
            };
            worker.RunWorkerCompleted+=delegate(object sender,System.ComponentModel.RunWorkerCompletedEventArgs e){
                bool cancelled=worker.CancellationPending;
                download=null;worker.Dispose();
                if(form.IsDisposed || cancelled){CleanStage(dir,false);if(!form.IsDisposed)form.Close();return;}
                Exception error=e.Error;
                if(error==null){
                    try{
                        message.Text=T("正在更新并重启…","Updating and restarting…");message.Refresh();
                        StartHelper(id,info);
                    }catch(Exception ex){error=ex;}
                    if(error==null){form.Close();Application.Exit();return;}
                }
                CleanStage(dir,false);
                open.Enabled=skip.Enabled=true;later.Text=T("稍后提醒","Later");open.Text=T("重试","Retry");
                message.Text=error is UnauthorizedAccessException?T("无法写入程序目录。请将悬浮窗移至可写目录后再试。","Move the widget to a writable folder and try again."):
                    error is InvalidDataException?T("文件校验失败，已保留当前版本。","Verification failed. Your current version was kept."):
                    T("更新失败，已保留当前版本。请检查网络和目录权限。","Update failed. Check your connection and folder permissions. Your version was kept.");
            };
            worker.RunWorkerAsync();
        };
        form.FormClosed+=delegate{updateDialog=null;};
        form.Disposed+=delegate{font.Dispose();};
        updateDialog=form;form.Show();
    }
    static void CheckUpdates(bool manual){
        if(updateBusy || (!manual && (!autoUpdates || UpdateTime()<nextUpdate)))return;
        if(updateDialog!=null){if(manual)updateDialog.Activate();return;}
        if(!manual && popup!=null && !popup.IsDisposed)return;
        updateBusy=true;updateNow.Enabled=false;updateNow.Text=T("正在检查更新…","Checking for updates…");
        var worker=new System.ComponentModel.BackgroundWorker();
        worker.DoWork+=delegate(object sender,System.ComponentModel.DoWorkEventArgs e){e.Result=LatestRelease();};
        worker.RunWorkerCompleted+=delegate(object sender,System.ComponentModel.RunWorkerCompletedEventArgs e){
            worker.Dispose();updateBusy=false;
            updateNow.Enabled=true;updateNow.Text=T("检查更新","Check for updates");
            if(!manual && !autoUpdates)return;
            if(e.Error!=null){
                nextUpdate=UpdateTime()+3600;SaveUpdates();
                if(manual)MessageBox.Show(T("暂时无法连接 GitHub，请稍后重试。","Could not check GitHub. Please try again later."),"Codex Reset Reminder");
                return;
            }
            var info=(ReleaseInfo)e.Result;
            lastSuccess=UpdateTime();
            available=info.VersionNumber()>currentVersion?info.VersionNumber().ToString(3):"";
            nextUpdate=lastSuccess+86400;SaveUpdates();
            if(OfferUpdate(info.VersionNumber(),manual))ShowRelease(info);
            else if(manual)MessageBox.Show(T("暂无更新，当前版本为 v","No update available. Current version is v")+currentVersion.ToString(3),"Codex Reset Reminder");
        };
        worker.RunWorkerAsync();
    }
    static void AddUpdateMenu(ContextMenuStrip menu){
        LoadUpdates();
        var root=new ToolStripMenuItem(T("软件更新","Software updates")+"   v"+currentVersion.ToString(3));
        var last=new ToolStripMenuItem{Enabled=false};
        var undo=new ToolStripMenuItem();
        undo.Click+=delegate{
            skipped="";
            if(!SaveUpdates())MessageBox.Show(T("无法保存更新偏好。","Could not save update preferences."));
            CheckUpdates(true);
        };
        menu.Opening+=delegate{
            root.Text=available!="" && skipped!=available?T("软件更新 · 新版 v","Software updates · New v")+available:T("软件更新   v","Software updates   v")+currentVersion.ToString(3);
            undo.Visible=skipped!="" && skipped==available;
            undo.Text=T("撤销跳过 v","Restore skipped v")+skipped;
            last.Text=lastSuccess==0?T("尚未成功检查","Not checked yet"):T("上次检查  ","Last checked  ")+DateTimeOffset.FromUnixTimeSeconds(lastSuccess).LocalDateTime.ToString("MM/dd HH:mm");
        };
        updateNow=new ToolStripMenuItem(T("检查更新","Check for updates"));
        updateNow.Click+=delegate{CheckUpdates(true);};
        var enabled=new ToolStripMenuItem(T("自动检查更新","Automatically check for updates")){Checked=autoUpdates};
        enabled.Click+=delegate{
            autoUpdates=!autoUpdates;enabled.Checked=autoUpdates;
            if(!SaveUpdates())MessageBox.Show(T("无法保存更新偏好。","Could not save update preferences."));
        };
        root.DropDownItems.Add(new ToolStripMenuItem(T("当前版本  v","Installed  v")+currentVersion.ToString(3)){Enabled=false});
        root.DropDownItems.Add(last);
        root.DropDownItems.Add(new ToolStripSeparator());
        root.DropDownItems.Add(updateNow);root.DropDownItems.Add(enabled);root.DropDownItems.Add(undo);menu.Items.Add(root);
    }
    static int UpdateTest(){
        updateFile=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()+".txt");
        try{
            Version newer=new Version(1,10,0,0);
            string json="{\"tag_name\":\"v1.10.0\",\"draft\":false,\"prerelease\":false,\"body\":\"Example\"}";
            using(var s=new MemoryStream(Encoding.UTF8.GetBytes(json))){
                if(ReadRelease(s).VersionNumber()!=newer)return 41;
            }
            if(!OfferUpdate(newer,false) || OfferUpdate(currentVersion,true) || OfferUpdate(new Version(1,1,3,0),false))return 42;
            foreach(string tag in new[]{"v1.4.0-beta","v1.4.0/other","https://example.com","v1.4",""}){
                if(new ReleaseInfo{tag_name=tag}.VersionNumber()!=null)return 43;
            }
            if(new ReleaseInfo{tag_name="v1.4.0",draft=true}.VersionNumber()!=null ||
               new ReleaseInfo{tag_name="v1.4.0",prerelease=true}.VersionNumber()!=null)return 44;
            string notes="### 中文\n新版\n\n### English\nNew version\n\n**Windows 10**";
            if(LocalNotes(notes)!=T("新版","New version") || LocalNotes("Example")!="Example")return 49;
            skipped=available="1.10.0";nextUpdate=UpdateTime()+3600;lastSuccess=UpdateTime();
            if(!SaveUpdates())return 45;
            skipped=available="";nextUpdate=lastSuccess=0;LoadUpdates();
            if(available!="1.10.0" || lastSuccess==0)return 50;
            if(OfferUpdate(newer,false) || !OfferUpdate(newer,true) || !OfferUpdate(new Version(2,0,0,0),false) || nextUpdate<=UpdateTime())return 46;
            autoUpdates=false;SaveUpdates();autoUpdates=true;LoadUpdates();
            if(autoUpdates || OfferUpdate(new Version(2,0,0,0),false) || !OfferUpdate(newer,true))return 47;
            var exe=Application.ExecutablePath;
            string hash=FileDigest(exe);
            VerifyPackage(exe,currentVersion,hash);
            try{VerifyPackage(exe,currentVersion,new string('0',64));return 51;}catch(InvalidDataException){}
            try{VerifyPackage(exe,newer,hash);return 52;}catch(InvalidDataException){}
            var asset=new ReleaseAsset{name=assetName,digest="sha256:"+hash,size=new FileInfo(exe).Length,
                browser_download_url=AssetUrl("v1.10.0")};
            var release=new ReleaseInfo{tag_name="v1.10.0",assets=new[]{asset}};
            if(GetAsset(release)!=asset)return 53;
            asset.digest=null;if(GetAsset(release)!=null)return 54;
            asset.digest="sha256:"+hash;asset.browser_download_url="https://example.org/"+assetName;
            if(GetAsset(release)!=null || AssetHost(new Uri("http://github.com/")) ||
               AssetHost(new Uri("https://github.com.example.org/")))return 55;
            return 0;
        }finally{File.Delete(updateFile);}
    }
    [STAThread] static int Main(string[] args) {
        SetProcessDPIAware();
        if(args.Contains("--icon-test")){
            foreach(int size in new[]{16,20,24,32,40,48,64,96,128,256}){
                using(var icon=LoadMark(size)){
                    if(icon==null || icon.Width!=size || icon.Height!=size)return 71;
                    using(var bmp=icon.ToBitmap()){
                        if(bmp.GetPixel(0,0).A>30 || bmp.GetPixel(size/2,size/2).A<240)return 72;
                    }
                }
            }
            using(var badge=new Badge{FormBorderStyle=FormBorderStyle.None,ShowInTaskbar=true})
            using(var usage=new UsageView()){
                foreach(Form f in new Form[]{badge,usage}){
                    if(SendMessage(f.Handle,0x7f,IntPtr.Zero,IntPtr.Zero)!=AppIcons.Small.Handle)return 73;
                    if(SendMessage(f.Handle,0x7f,new IntPtr(1),IntPtr.Zero)!=AppIcons.Large.Handle)return 74;
                }
            }
            return 0;
        }
        if(args.Length==5 && args[0]=="--apply-update")return ApplyUpdate(args);
        if(args.Contains("--update-test")){chinese=!args.Contains("en");return UpdateTest();}
        if(args.Contains("--update-check")){
            try{Console.WriteLine("Latest stable: "+LatestRelease().tag_name);return 0;}
            catch(Exception e){Console.WriteLine(e.Message);return 48;}
        }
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
        if(args.Contains("--alarm-test")){
            for(int selected=7;selected<sounds.Length;selected++)
            using(var stream=typeof(Reminder).Assembly.GetManifestResourceStream(music[selected-7]))
            using(var player=new System.Media.SoundPlayer(stream)){
                player.Load();Console.WriteLine("Embedded WAV bytes: "+stream.Length);
                if(stream.Length<500000)return 1;
            }
            return 0;
        }
        if(args.Contains("--wav")){File.WriteAllBytes("sample.wav",Chimes(args.Contains("--attention")?6:0));return 0;}
        if(args.Contains("--details-preview")){
            if(args.Length>=2)chinese=CultureInfo.GetCultureInfo(args[1]).TwoLetterISOLanguageName=="zh";
            if(args.Contains("demo")){
                latest=DateTimeOffset.Now;pending=latest.ToUnixTimeSeconds()+8100;used=78;
                week=new Window{used_percent=13,resets_at=pending+345600};
            }else Scan();
            using(var bmp=RenderDetails(args.Contains("125")?1.25f:1f,args.Contains("dark"),0))bmp.Save("details.png");
            return 0;
        }
        if(args.Contains("--self-test"))return SelfTest();
        if(args.Contains("--regress")){
            string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
            home=tmp;
            string path=Path.Combine(tmp,"sessions","test.jsonl");Directory.CreateDirectory(Path.GetDirectoryName(path));
            try{
                DateTime stamp=DateTime.UtcNow.AddHours(-2);
                string row="{\"timestamp\":\"TIME\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":{\"limit_id\":\"codex\",\"primary\":{\"used_percent\":81,\"window_minutes\":300,\"resets_at\":1798344310}}}}\n";
                pending=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+1200;long preserved=pending;
                File.WriteAllText(path,row.Replace("TIME",DateTime.UtcNow.AddMinutes(-10).ToString("o")));File.SetLastWriteTimeUtc(path,stamp);
                Scan();if(!Stale() || pending!=preserved)return 3;
                File.AppendAllText(path,row.Replace("TIME",DateTime.UtcNow.ToString("o")).Replace(":81,",":6,").Replace("1798344310","1798353559"));File.SetLastWriteTimeUtc(path,stamp);
                Scan();if(used!=6 || pending!=1798353559 || Stale())return 4;
                Scan();if(used!=6)return 5;
                var auth=new Entry{timestamp=DateTimeOffset.UtcNow,primary=new Window{used_percent=10,resets_at=pending}};
                ApplyEntry(auth,true);
                ApplyEntry(new Entry{timestamp=auth.timestamp.AddSeconds(1),primary=new Window{used_percent=9,resets_at=pending}},false);
                if(used!=10)return 6;
                ApplyEntry(new Entry{timestamp=auth.timestamp.AddSeconds(2),primary=new Window{used_percent=11,resets_at=pending}},false);
                if(used!=11)return 7;
                Console.WriteLine("PASS: delayed 9% rejected after 10%, 11% accepted.");
                Console.WriteLine("PASS: fixed file timestamp, changed length, stale data suppression, 81 -> 6, reset updated.");return 0;
            }finally{File.Delete(path);Directory.Delete(Path.GetDirectoryName(path));Directory.Delete(tmp);}
        }
        if(args.Contains("--live-check")){
            Directory.CreateDirectory(folder);
            var result=QueryLimits();
            if(result==null || result.primary==null || string.IsNullOrEmpty(result.identity))return 2;
            ApplyEntry(result,true);
            Console.WriteLine("Live: "+used+"% "+pending+" weekly "+(week==null?"n/a":week.used_percent+"%"));return 0;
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
            LoadLastAccount();
            LoadState();
            Application.EnableVisualStyles();
            var menu=new ContextMenuStrip();
            status=new ToolStripMenuItem(T("读取中","Loading…")){Enabled=false};
            menu.Items.Add(status);
            var account=new ToolStripMenuItem(){Enabled=false};
            menu.Items.Add(account);
            menu.Opening+=delegate {
                account.Text=paused?reason:!string.IsNullOrEmpty(accountLabel)?T("当前账号  ","Current account  ")+accountLabel:T("自动跟随 Codex 账号","Following Codex account");
            };
            menu.Items.Add(T("立即刷新","Refresh now"),null,delegate {Poll(true);Check();});
            menu.Items.Add(T("用量详情","Usage details"),null,delegate {OpenDetails();});
            var show=menu.Items.Add(T("显示悬浮窗","Show widget"),null,delegate {OpenPanel();});
            var hide=menu.Items.Add(T("隐藏悬浮窗","Hide widget"),null,delegate {if(panel!=null)panel.Hide();});
            menu.Opening+=delegate {hide.Visible=panel!=null && panel.Visible;show.Visible=panel==null || !panel.Visible;};
            AddSoundMenu(menu);
            menu.Items.Add(T("预览提醒","Preview reminder"),null,delegate {ShowNotice(DateTimeOffset.Now.ToUnixTimeSeconds(),true);});
            startup=new ToolStripMenuItem(T("登录时启动","Start at sign-in"));
            using(var key=Registry.CurrentUser.OpenSubKey(run)) startup.Checked=key!=null && key.GetValue(name)!=null;
            startup.Click+=delegate {
                try{using(var key=Registry.CurrentUser.CreateSubKey(run)) {
                    if(startup.Checked)key.DeleteValue(name,false);
                    else key.SetValue(name,"\""+Application.ExecutablePath+"\" --tray");
                    startup.Checked=!startup.Checked;
                }}catch(Exception){MessageBox.Show(T("无法修改登录启动设置。","Could not update sign-in settings."));}
            };
            menu.Items.Add(startup);
            AddUpdateMenu(menu);
            menu.Items.Add(T("退出","Exit"),null,delegate {Application.Exit();});
            using(tray=new NotifyIcon {Icon=AppIcons.Small,ContextMenuStrip=menu,Visible=true})
            using(var timer=new Timer {Interval=5000}) {
                Check();
                timer.Tick+=delegate {Check();Poll(false);CheckUpdates(false);};
                timer.Start();
                tray.MouseClick+=(s,e)=>{if(e.Button==MouseButtons.Left)OpenPanel();};
                var pulse=new Timer {Interval=750};
                bool initial=!args.Contains("--tray");
                pulse.Tick+=delegate {
                    if(!awaitingAccount && !paused && snoozeUntil>0 && DateTimeOffset.UtcNow.ToUnixTimeSeconds()>=snoozeUntil)ShowNotice(snoozeOrigin,false);
                    if(nextPoll==0)Poll(true);
                    if(initial || wake.WaitOne(0)){
                        bool firstShow=initial;initial=false;OpenPanel();
                        if(firstShow)ReportStartup(args);
                        if(args.Contains("--details") && details==null)OpenDetails();
                    }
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
