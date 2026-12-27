using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;
[assembly: AssemblyTitle("UVC2Cymple · Steam Frame 安装助手")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyInformationalVersion("1.1.0-rc1")]

internal static class Bridge {
    public const string Version="1.1.0-rc1";
    public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UVC2Cymple","Setup",Version);
    public static string Sha(byte[] bytes) {
        using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    public static void Prepare() {
        Directory.CreateDirectory(Root);
        foreach (var f in Payload.Files) {
            string path=Path.Combine(Root,f.Key);
            if (File.Exists(path) && Sha(File.ReadAllBytes(path))==f.Value) continue;
            using (var data=Assembly.GetExecutingAssembly().GetManifestResourceStream(f.Key))
            using (var bytes=new MemoryStream()) {
                data.CopyTo(bytes);
                byte[] raw=bytes.ToArray();
                if (Sha(raw)!=f.Value) throw new Exception("内置文件校验失败 "+f.Key);
                File.WriteAllBytes(path,raw);
            }
        }
    }
    static string Quote(string text) {
        return "\"" + Regex.Replace(text, "(\\\\*)\"", "$1$1\\\"") + "\"";
    }
    #if SETUP_TEST
    public static Func<string[],string> Mock;
    #endif
    static string Run(int timeout,params string[] args) {
        #if SETUP_TEST
        if(Mock!=null) return Mock(args);
        #endif
        using (var p=new Process()) {
            p.StartInfo=new ProcessStartInfo(Path.Combine(Root,"adb.exe"),string.Join(" ",args.Select(Quote))) {
                WorkingDirectory=Root, UseShellExecute=false, CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
            p.Start();
            var stdout=p.StandardOutput.ReadToEndAsync();
            var stderr=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(timeout*1000)) {
                try {p.Kill();} catch {}
                throw new Exception("操作超时，请检查 USB 连接并重新刷新状态。");
            }
            string message=(stdout.Result+"\n"+stderr.Result).Trim();
            if(p.ExitCode!=0) throw new Exception(message.Length>0?message:"ADB 操作失败，请重新连接。");
            return message;
        }
    }
    static string Shell(string serial,string command,int seconds=12) {
        return Run(seconds,"-s",serial,"shell",command);
    }
    const string Check=@"test $(uname -s) = Linux && test $(uname -m) = aarch64 &&
test $(id -un) = steamos && test ""$HOME"" = /home/steamos &&
grep -qx 'ID=steamos' /etc/os-release &&
test -x /opt/steamvr/tools/eyetracking/bin/linuxarm64/eyetracking || exit 45
echo FRAME_OK
export XDG_RUNTIME_DIR=/run/user/$(id -u)
export DBUS_SESSION_BUS_ADDRESS=unix:path=$XDG_RUNTIME_DIR/bus
if test -e ""$HOME/.config/systemd/user/uvc2cymple.service""; then
 echo INSTALLED
 head -c 40 ""$HOME/UVC2Cymple/version.txt"" 2>/dev/null || echo legacy
 echo
 if test -f ""$HOME/UVC2Cymple/setup.conf""; then printf 'CONFIG='; head -c 100 ""$HOME/UVC2Cymple/setup.conf""; fi
fi
if test -f /etc/udev/rules.d/71-uvc2cymple.rules; then echo HAS_RULE; fi
printf 'STATE='; systemctl --user is-active uvc2cymple.service || true
echo END";
    public static string Info(string serial) {
        string ret=Shell(serial,Check.Replace("\r",""));
        if(!ret.StartsWith("FRAME_OK") || !ret.EndsWith("END")) throw new Exception("设备没有通过 Steam Frame 原生系统检测。");
        return ret;
    }
    public static bool ValidSerial(string serial) {
        return Regex.IsMatch(serial,@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,125}\z") &&
            !serial.StartsWith("emulator-");
    }
    public static List<string> Scan(out string note) {
        Prepare();
        string text=Run(14,"devices","-l");
        var devices=new List<string>();
        var notes=new List<string>();
        foreach (var line in text.Split('\n')) {
            var fields=Regex.Split(line.Trim(),@"\s+");
            if (fields.Length<2 || !ValidSerial(fields[0])) continue;
            if(fields[1]=="unauthorized") notes.Add("请在头显中允许 USB 调试。");
            if(fields[1]=="offline") notes.Add("调试设备离线，请唤醒头显并重插数据线。");
            if(fields[1]!="device") continue;
            try {Info(fields[0]); devices.Add(fields[0]);}
            catch {notes.Add("已跳过未通过 SteamOS、ARM64 和原生眼追组件检查的设备。");}
        }
        note=string.Join("\r\n",notes);
        return devices;
    }
    public static bool PrivateIp(string ip) {
        IPAddress a;
        if(!IPAddress.TryParse(ip,out a) || ip!=a.ToString()) return false;
        byte[] b=a.GetAddressBytes();
        return b.Length==4 && b[3]!=255 && (b[0]==10 || (b[0]==192 && b[1]==168) ||
            (b[0]==172 && b[1]>=16 && b[1]<=31));
    }
    public static bool CameraId(string id) {return Regex.IsMatch(id,@"\A[0-9a-f]{4}:[0-9a-f]{4}\z");}
    public static string Operate(string serial,string verb,string id,string pc,string format,bool autostart,bool grant,Action<string> log) {
        if(!ValidSerial(serial) || !Regex.IsMatch(verb,@"\A(install|remove|start|stop|probe|status)\z") ||
           (id!="auto" && !CameraId(id)) || (pc!="auto" && !PrivateIp(pc)) ||
           !Regex.IsMatch(format,@"\A(auto|mjpeg|yuyv|uyvy)\z")) throw new Exception("设备或参数无效。");
        var info=Info(serial);
        if(verb=="install" && grant && !CameraId(id)) throw new Exception("请先填写摄像头 VID:PID。");
        string temp=Shell(serial,"umask 077; mktemp -d /home/steamos/.uvc2cymple.XXXXXXXXXX");
        if(!Regex.IsMatch(temp,@"\A/home/steamos/\.uvc2cymple\.[A-Za-z0-9]{10}\z")) throw new Exception("创建安装目录失败。");
        try {
            var files=new List<string>{"manage.sh"};
            if(verb=="install") { files.Add("sender"); files.Add("usb-rule.sh"); }
            if(verb=="remove") files.Add("usb-rule.sh");
            log("正在传输并核验安装文件…");
            foreach(string name in files) {
                Run(25,"-s",serial,"push",Path.Combine(Root,name),temp+"/"+name);
                if(!Shell(serial,"sha256sum "+temp+"/"+name).StartsWith(Payload.Files[name]+" "))
                    throw new Exception("传输校验失败 "+name);
            }
            string result="";
            if(verb=="remove" && info.Contains("HAS_RULE")) {
                Shell(serial,"sudo -n bash "+temp+"/usb-rule.sh remove || { echo '请在头显终端运行 sudo bash ~/UVC2Cymple/usb-rule.sh remove 后重试卸载'; exit 1; }");
            }
            log(verb=="probe"?"正在试拍 5 秒，期间暂停发送…":"正在执行并检查用户服务…");
            result=Shell(serial,"bash "+temp+"/manage.sh "+verb+" "+id+" "+pc+" "+format+" "+(autostart?"yes":"no"),38);
            if(verb=="install" && grant) {
                try {
                    Shell(serial,"sudo -n bash "+temp+"/usb-rule.sh "+id);
                    result+="\n权限规则已添加。请拔下摄像头后重新插入。";
                } catch {
                    result+="\n未写入 USB 权限规则。若遇到权限错误，请在头显终端执行后重插摄像头：\nsudo bash ~/UVC2Cymple/usb-rule.sh "+id;
                }
            }
            if(verb=="install" && !Shell(serial,"sha256sum /home/steamos/UVC2Cymple/uvc2cymple").StartsWith(Payload.Files["sender"]+" "))
                throw new Exception("头显程序校验失败，请重新安装。");
            return result;
        } finally {
            try {Shell(serial,"cd "+temp+" && rm -f -- manage.sh sender usb-rule.sh version config service prev.service prev.version.txt prev.setup.conf prev.usb-rule.sh prev.uvc2cymple && rmdir "+temp);} catch {}
        }
    }
}
internal sealed class Setup : Form {
    static readonly Color Ink=Color.FromArgb(22,40,58), Soft=Color.FromArgb(72,96,114),
        Accent=Color.FromArgb(0,107,105), Pale=Color.FromArgb(233,242,243);
    readonly ComboBox devices=new ComboBox(), format=new ComboBox();
    readonly TextBox address=new TextBox(), camera=new TextBox(), log=new TextBox();
    readonly CheckBox auto=new CheckBox(), grant=new CheckBox();
    readonly List<Button> commands=new List<Button>();
    Label state, sub;
    Button apply;
    bool busy,installed,infoHasRule;
    string selected {get {return devices.SelectedItem as string;}}
    static Font Face(float size,bool bold=false) {return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular);}
    T Put<T>(T view,int x,int y,int w,int h) where T:Control {
        view.SetBounds(x,y,w,h);
        Controls.Add(view);
        return view;
    }
    Label Caption(string text,int x,int y,int w,int h,float size,Color color,bool bold=false) {
        return Put(new Label{Text=text,Font=Face(size,bold),ForeColor=color,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h);
    }
    Button ActionButton(string title,int x,int y,int w,string code,bool primary=false) {
        var b=Put(new Button{Text=title,Tag=code,FlatStyle=FlatStyle.Flat,Font=Face(10,true),
            BackColor=primary?Accent:Pale, ForeColor=primary?Color.White:code=="remove"?Color.Maroon:Ink,
            Cursor=Cursors.Hand},x,y,w,40);
        b.FlatAppearance.BorderSize=0;
        b.Click+=async delegate {await Execute(code);};
        commands.Add(b);
        return b;
    }
    public Setup() {
        SuspendLayout();
        Text="UVC2Cymple   /   Steam Frame 安装助手";
        Font=Face(10);
        ForeColor=Ink;
        BackColor=Color.White;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(744,720);
        AutoScroll=false;
        AutoScaleDimensions=new SizeF(96F,96F);
        AutoScaleMode=AutoScaleMode.Dpi;
        Caption("UVC2Cymple",28,16,330,42,20,Ink,true);
        Caption("STEAM FRAME   /   单目嘴捕     1.1.0 RC1",392,24,331,30,10,Accent,true).TextAlign=ContentAlignment.MiddleRight;
        Caption("在 Steam 设置 → 系统中启用开发者模式，用后脑勺的 USB-C 数据口连接电脑。",30,63,698,28,10,Soft);
        Caption("01    连接头显",30,104,195,28,11,Accent,true);
        state=Caption("等待检测",232,104,484,28,10,Ink,true);
        state.TextAlign=ContentAlignment.MiddleRight;
        devices.DropDownStyle=ComboBoxStyle.DropDownList;
        Put(devices,32,146,534,32);
        devices.SelectionChangeCommitted+=async delegate { await Execute("inspect"); };
        ActionButton("刷新设备",581,139,133,"refresh");
        sub=Caption("只识别原生 Steam Frame。若提示授权，请在头显中允许 USB 调试。",30,181,690,28,9,Soft);
        Caption("02    发送设置",30,219,220,27,11,Accent,true);
        Caption("电脑 IPv4 · 留空自动发现",30,253,260,24,9,Soft);
        Caption("摄像头 VID:PID · 单相机可留空",302,253,243,24,9,Soft);
        Caption("采集格式",556,253,160,24,9,Soft);
        Put(address,32,282,254,32).MaxLength=15;
        Put(camera,304,282,235,32).MaxLength=9;
        format.DropDownStyle=ComboBoxStyle.DropDownList;
        format.Items.AddRange(new object[]{"自动选择","MJPEG","YUYV","UYVY"});
        Put(format,558,281,156,32).SelectedIndex=0;
        Put(auto,32,319,245,29).Text="登录头显时自动启动";
        auto.Checked=true;
        Put(grant,304,319,406,29).Text="为填写的 USB 摄像头型号设置访问权限";
        Caption("自动发现仅在收到心跳时采集。固定 IP 会持续发送，请仅在可信局域网使用。",30,353,690,26,9,Soft);
        apply=ActionButton("安装并启动",32,399,180,"install",true);
        ActionButton("开始",222,399,82,"start");
        ActionButton("停止",314,399,82,"stop");
        ActionButton("试拍 5 秒",406,399,104,"probe");
        ActionButton("日志",520,399,85,"status");
        ActionButton("卸载",615,399,99,"remove");
        Caption("03    操作记录",30,459,236,30,11,Accent,true);
        log.Multiline=true; log.ReadOnly=true;
        Put(log,32,497,682,150); log.ScrollBars=ScrollBars.Vertical;
        log.BackColor=Color.FromArgb(243,247,249); log.ForeColor=Ink;
        log.BorderStyle=BorderStyle.None; log.Font=Face(9);
        var footer=Caption("安装后接入 UVC 摄像头，在电脑 Cymple 中启用单目嘴捕并检查预览。",30,666,691,28,9,Soft);
        FormClosing+=delegate(object s,FormClosingEventArgs e) { if(busy && e.CloseReason==CloseReason.UserClosing) {e.Cancel=true; Write("操作中，请稍候再关闭。");} };
        EnableActions();
        Load+=delegate {
            log.Height=footer.Top-log.Top-16;
            AutoScroll=footer.Bottom>ClientSize.Height || apply.Right>ClientSize.Width;
        };
        ResumeLayout(false);
        var screen=Screen.FromControl(this).WorkingArea;
        if(Height>screen.Height || Width>screen.Width)
            Size=new Size(Math.Min(Width+22,screen.Width-16),Math.Min(Height,screen.Height-16));
    }
    void Write(string line) {
        if(InvokeRequired) {BeginInvoke(new Action<string>(Write),line);return;}
        log.AppendText(line.Replace("\r","").Replace("\n","\r\n")+"\r\n");
    }
    void EnableActions() {
        devices.Enabled=!busy && devices.Items.Count>0;
        camera.Enabled=address.Enabled=format.Enabled=auto.Enabled=grant.Enabled=!busy;
        foreach(var b in commands) b.Enabled=!busy && ((string)b.Tag=="refresh" ||
            (selected!=null && (installed || b==apply)));
        apply.BackColor=apply.Enabled?Accent:Pale;
        apply.Text=installed?"更新并应用设置":"安装并启动";
        UseWaitCursor=busy;
    }
    void Bind(string info,bool reload) {
        installed=info.Contains("\nINSTALLED");
        infoHasRule=info.Contains("HAS_RULE");
        var m=Regex.Match(info,@"STATE=([a-z-]+)");
        string status=m.Groups[1].Value;
        state.Text=installed?"已安装  ·  "+(status=="active"?"服务运行中":status=="activating"?"正在重试":status=="inactive"?"已停止":status):"已连接  ·  未安装";
        sub.Text=installed?"更新会保存当前设置并重启嘴捕服务。试拍仅在头显本地进行。":"已确认 SteamOS ARM64。请核对接收电脑和摄像头设置。";
        if(!reload) return;
        var cfg=Regex.Match(info,@"CONFIG=(\S+) (\S+) (\S+) (yes|no)");
        grant.Checked=false;
        if(cfg.Success) {
            camera.Text=cfg.Groups[1].Value=="auto"?"":cfg.Groups[1].Value;
            address.Text=cfg.Groups[2].Value=="auto"?"":cfg.Groups[2].Value;
            format.SelectedIndex=Math.Max(0,Array.IndexOf(new[]{"auto","mjpeg","yuyv","uyvy"},cfg.Groups[3].Value));
            auto.Checked=cfg.Groups[4].Value=="yes";
        } else {
            camera.Clear(); address.Clear(); format.SelectedIndex=0; auto.Checked=true;
        }
    }
    public async Task Execute(string op) {
        if(busy)return;
        busy=true; EnableActions();
        string id=camera.Text.Trim().ToLowerInvariant(), pc=address.Text.Trim();
        string fmt=new[]{"auto","mjpeg","yuyv","uyvy"}[format.SelectedIndex];
        if(id=="")id="auto"; if(pc=="")pc="auto";
        bool enable=auto.Checked, rule=grant.Checked;
        try {
            if(op=="refresh") {
                installed=false;
                devices.Items.Clear(); log.Clear();
                state.Text="正在识别 USB 设备…";
                string note=null;
                var list=await Task.Run(()=>Bridge.Scan(out note));
                if(note!="")Write(note);
                foreach(var item in list)devices.Items.Add(item);
                if(list.Count!=1) {
                    state.Text=list.Count==0?"未检测到头显":"请在列表中选择头显";
                    sub.Text=list.Count==0?"请确认开发者模式和数据线，并在头显中允许 USB 调试。":"已连接多台设备，不会自动安装。";
                    if(list.Count==0) Write("未找到可用的 Steam Frame。请确认 Windows 已识别 ADB Interface，重新插拔后点“刷新设备”。");
                    return;
                }
                devices.SelectedIndex=0;
                op="inspect";
            }
            string serial=selected;
            if(serial==null) return;
            if(op=="inspect") {
                installed=false;
                Bind(await Task.Run(()=>Bridge.Info(serial)),true);
                Write("设备检查通过。"+state.Text);
                if(infoHasRule) Write("已检测到本工具的 USB 规则。取消勾选不会移除已设置的规则，卸载时会尝试清除。");
                return;
            }
            if(op=="install" || op=="probe") {
                if(id!="auto" && !Bridge.CameraId(id)) throw new Exception("摄像头编号格式示例 1234:abcd。单相机可留空。");
                if(op=="install" && pc!="auto" && !Bridge.PrivateIp(pc)) throw new Exception("请填写接收电脑的私网 IPv4，例如 192.168.1.10，或留空。");
                if(op=="install" && rule && id=="auto") throw new Exception("设置权限前请填写摄像头 VID:PID。");
            } else {id="auto";pc="auto";}
            if(op=="remove" && MessageBox.Show(this,"停止并卸载 UVC2Cymple、登录启动项和本工具创建的 USB 规则？官方眼追不会被卸载。","确认卸载",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            if(op=="install" && rule && MessageBox.Show(this,"将尝试使用头显上的 sudo 为 "+id+" 型号的 UVC 设备添加持久访问规则，适用于该设备的所有接口。是否继续？","确认 USB 权限",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            string message=await Task.Run(()=>Bridge.Operate(serial,op,id,pc,fmt,enable,rule,Write));
            Write(message);
            Bind(await Task.Run(()=>Bridge.Info(serial)),op=="install" || op=="remove");
            if(op=="install") {
                Write("安装与程序校验完成。请在 PC 预览确认是否有画面，服务启动不代表图像已送达。");
                if(!message.Contains("AUTOSTART="+(enable?"enabled":"disabled")))
                    Write("登录自启状态与设置不符，请检查上方操作记录。");
            }
            if(message.Contains("No matching UVC")) Write("未找到对应 UVC 相机。若 USB 口仍连接电脑，安装后再接入相机即可。");
            if(message.Contains("Camera open failed") || message.Contains("Permission denied"))
                Write("请检查相机占用和 USB 权限。填写设备编号后可尝试勾选访问权限并更新。");
            if(op=="probe")Write("试拍完成，已恢复此前的运行状态。");
            if(op=="remove")Write("卸载完成。若之前添加了规则，请重插摄像头。");
        } catch(Exception e) {
            Write("操作未完成 · "+e.Message);
            if(e.Message.Contains("Camera open failed") || e.Message.Contains("Permission denied"))
                Write("请关闭其他摄像头应用，检查 VID:PID 和访问权限。");
            if(e.Message.Contains("No matching UVC")) Write("没有匹配的相机，请检查接线和 VID:PID。");
            if(op=="inspect" || op=="refresh") {devices.Items.Clear();installed=false;state.Text="检测未完成，请刷新";}
        } finally { busy=false; EnableActions(); }
    }
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using(var mutex=new Mutex(false,@"Local\UVC2CympleSetup")) {
            try { if(!mutex.WaitOne(0)) { MessageBox.Show("安装助手已在运行。");return 2; } } catch(AbandonedMutexException) {}
            using(var app=new Setup()) {
                if(args.Length==1 && args[0]=="--check") {
                    Bridge.Prepare();
                    if(Bridge.PrivateIp("0.0.0.0") || !Bridge.PrivateIp("192.168.1.5") ||
                       Bridge.ValidSerial("192.168.1.2:5555") || Bridge.CameraId("bad"))return 3;
                    app.Opacity=0; app.ShowInTaskbar=false; app.Show(); app.PerformLayout(); app.Write("安装助手已就绪。请连接头显后刷新设备。");
                    using(var bmp=new Bitmap(app.Width,app.Height)) {
                        app.DrawToBitmap(bmp,new Rectangle(Point.Empty,app.Size));
                        bmp.Save("setup-preview.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    return 0;
                }
                app.Shown+=async delegate {await app.Execute("refresh");};
                Application.Run(app);
            }
        }
        return 0;
    }
}
