using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;
using System.Windows.Automation;

namespace MarketAtEase.Desktop
{
    internal sealed class WindowTarget
    {
        public IntPtr Handle;
        public uint ProcessId;
        public string Title;
        public string ProcessName;
        public override string ToString() { return Title + "  [" + ProcessName + "]"; }
    }

    internal sealed class ControlInfo
    {
        public AutomationElement Element;
        public string Name;
        public string Role;
        public bool Enabled;
        public override string ToString() { return Role + " | " + Name + (Enabled ? "" : " (uitgeschakeld)"); }
    }

    internal static class DesktopController
    {
        private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
        private const uint KEYUP = 2, UNICODE = 4, LEFTDOWN = 2, LEFTUP = 4, WHEEL = 0x800;
        private static readonly Dictionary<string, ushort> Keys = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase) {
            {"enter",13}, {"return",13}, {"tab",9}, {"escape",27}, {"esc",27}, {"backspace",8}, {"home",36}, {"end",35},
            {"pageup",33}, {"pagedown",34}, {"up",38}, {"down",40}, {"left",37}, {"right",39}
        };
        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct Point { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public int dx,dy; public uint mouseData,flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { public ushort vk,scan; public uint flags,time; public UIntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public MouseInput mouse; [FieldOffset(0)] public KeyboardInput keyboard; }
        [StructLayout(LayoutKind.Sequential)] private struct Input { public uint type; public InputUnion data; }
        private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int count);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd,int command);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
        [DllImport("user32.dll", SetLastError=true)] private static extern uint SendInput(uint count,Input[] inputs,int size);

        public static List<WindowTarget> Windows()
        {
            var list = new List<WindowTarget>();
            uint own=(uint)Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr hwnd,IntPtr parameter) {
                if(!IsWindowVisible(hwnd)) return true;
                int length=GetWindowTextLength(hwnd);if(length<=0)return true;
                uint pid;GetWindowThreadProcessId(hwnd,out pid);if(pid==0||pid==own)return true;
                var text=new StringBuilder(length+1);GetWindowText(hwnd,text,text.Capacity);
                try { using(var process=Process.GetProcessById((int)pid)) {
                    if(process.ProcessName.Equals("codex-computer-use",StringComparison.OrdinalIgnoreCase)||process.ProcessName.Equals("TextInputHost",StringComparison.OrdinalIgnoreCase))return true;
                    list.Add(new WindowTarget{Handle=hwnd,ProcessId=pid,Title=text.ToString(),ProcessName=process.ProcessName});
                }}catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                return true;
            },IntPtr.Zero);
            return list.OrderBy(w=>w.Title,StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static void Verify(WindowTarget window)
        {
            uint pid;
            if (!IsWindow(window.Handle) || GetWindowThreadProcessId(window.Handle,out pid)==0 || pid!=window.ProcessId)
                throw new InvalidOperationException("Het gekozen venster is gesloten. Vernieuw de vensterlijst.");
        }

        public static void Activate(WindowTarget window, CancellationToken cancel)
        {
            Verify(window); cancel.ThrowIfCancellationRequested();
            if(IsIconic(window.Handle)) ShowWindowAsync(window.Handle,9); SetForegroundWindow(window.Handle);
            for (int i=0;i<15;i++) {
                if (GetForegroundWindow()==window.Handle) return;
                cancel.ThrowIfCancellationRequested(); Thread.Sleep(40);
            }
            throw new InvalidOperationException("Windows geeft dit venster geen focus. Klik het venster aan en probeer opnieuw.");
        }

        private static void VerifyFocus(WindowTarget window)
        {
            Verify(window);
            if (GetForegroundWindow()!=window.Handle) throw new InvalidOperationException("De focus is gewijzigd. Opdracht gestopt om het verkeerde venster te voorkomen.");
        }

        public static List<ControlInfo> Controls(WindowTarget window, CancellationToken cancel)
        {
            Verify(window);
            var found = new List<ControlInfo>();
            var queue = new Queue<AutomationElement>(); queue.Enqueue(AutomationElement.FromHandle(window.Handle));
            var walker = TreeWalker.ControlViewWalker;
            int visited=0;
            while (queue.Count>0 && visited++<350 && found.Count<150)
            {
                cancel.ThrowIfCancellationRequested();
                var element=queue.Dequeue();
                try {
                    var info=element.Current;
                    if (!info.IsOffscreen && !String.IsNullOrWhiteSpace(info.Name) && !info.IsPassword)
                        found.Add(new ControlInfo { Element=element, Name=info.Name, Role=info.ControlType.ProgrammaticName.Replace("ControlType.",""), Enabled=info.IsEnabled });
                    int children=0;
                    for (var child=walker.GetFirstChild(element);child!=null && children++<100 && queue.Count<350;child=walker.GetNextSibling(child)) queue.Enqueue(child);
                } catch (ElementNotAvailableException) {} catch (InvalidOperationException) {}
            }
            return found;
        }

        public static string Inspect(WindowTarget window, CancellationToken cancel)
        {
            var controls=Controls(window,cancel);
            return "Venster: " + window.Title + Environment.NewLine + String.Join(Environment.NewLine, controls.Select(c=>c.ToString()));
        }

        private static ControlInfo Find(WindowTarget window,string name,CancellationToken cancel)
        {
            var matches=Controls(window,cancel).Where(c=>c.Enabled && String.Equals(c.Name,name,StringComparison.CurrentCultureIgnoreCase)).ToList();
            if (matches.Count==0) throw new InvalidOperationException("Geen zichtbare, actieve bediening met naam: " + name + ". Gebruik 'bekijk' voor namen.");
            if (matches.Count!=1) throw new InvalidOperationException("Meerdere bedieningen heten '" + name + "'. Kies een unieke naam of klik zelf.");
            return matches[0];
        }

        public static string Run(WindowTarget window, DesktopAction action, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (action.Kind==ActionKind.Inspect) return Inspect(window,cancel);
            if (action.Kind==ActionKind.Wait) { if(cancel.WaitHandle.WaitOne(action.Amount*1000)) cancel.ThrowIfCancellationRequested(); return "Gewacht."; }
            Activate(window,cancel);
            switch(action.Kind)
            {
                case ActionKind.Click:
                    var control=Find(window,action.Text,cancel); VerifyFocus(window); cancel.ThrowIfCancellationRequested();
                    object pattern;
                    if (control.Element.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)) ((InvokePattern)pattern).Invoke();
                    else if (control.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern)) ((SelectionItemPattern)pattern).Select();
                    else if (control.Element.TryGetCurrentPattern(TogglePattern.Pattern,out pattern)) ((TogglePattern)pattern).Toggle();
                    else {
                        System.Windows.Point p;
                        if (!control.Element.TryGetClickablePoint(out p)) throw new InvalidOperationException("Dit onderdeel heeft geen betrouwbare klikpositie.");
                        Point point=new Point { x=(int)p.X,y=(int)p.Y }; MoveInside(window,point);
                        Send(new[]{Mouse(LEFTDOWN,0),Mouse(LEFTUP,0)});
                    }
                    return "Geklikt: "+action.Text;
                case ActionKind.Type:
                    VerifyFocus(window); TypeText(window,action.Text,cancel); return "Tekst ingevoerd.";
                case ActionKind.Key:
                    VerifyFocus(window); SendKey(Keys[action.Text]); return "Toets: "+action.Text;
                case ActionKind.Navigate:
                    if (!new[]{"msedge","chrome","firefox","brave","opera","DuckDuckGo"}.Contains(window.ProcessName,StringComparer.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Kies een geopend browservenster.");
                    VerifyFocus(window); Send(new[]{Keyboard(17,0,0),Keyboard(76,0,0),Keyboard(76,0,KEYUP),Keyboard(17,0,KEYUP)});
                    Thread.Sleep(150); TypeText(window,action.Text,cancel); VerifyFocus(window); SendKey(13); return "Webadres geopend: "+action.Text;
                case ActionKind.Scroll:
                    Rect bounds; if(!GetWindowRect(window.Handle,out bounds)) throw new InvalidOperationException("Venster niet beschikbaar.");
                    MoveInside(window,new Point{x=(bounds.left+bounds.right)/2,y=(bounds.top+bounds.bottom)/2});
                    for(int i=0;i<action.Amount;i++) {
                        cancel.ThrowIfCancellationRequested(); VerifyFocus(window); Send(new[]{Mouse(WHEEL,action.Text=="omlaag"?-120:120)}); Thread.Sleep(60);
                    }
                    return "Gescrolld: "+action.Text+" "+action.Amount;
                default: throw new InvalidOperationException("Niet ondersteunde actie.");
            }
        }

        private static void MoveInside(WindowTarget window,Point point)
        {
            VerifyFocus(window);
            if (GetAncestor(WindowFromPoint(point),2)!=window.Handle) throw new InvalidOperationException("De doelpositie wordt door een ander venster bedekt.");
            if(!SetCursorPos(point.x,point.y)) throw new InvalidOperationException("Muispositie kon niet worden ingesteld.");
            VerifyFocus(window);
        }
        private static void TypeText(WindowTarget window,string text,CancellationToken cancel)
        {
            foreach(char ch in text) {
                cancel.ThrowIfCancellationRequested(); VerifyFocus(window);
                Send(new[]{Keyboard(0,ch,UNICODE),Keyboard(0,ch,UNICODE|KEYUP)});
            }
        }
        private static void SendKey(ushort key) { Send(new[]{Keyboard(key,0,0),Keyboard(key,0,KEYUP)}); }
        private static Input Keyboard(ushort key,ushort scan,uint flags) { return new Input{type=INPUT_KEYBOARD,data=new InputUnion{keyboard=new KeyboardInput{vk=key,scan=scan,flags=flags}}}; }
        private static Input Mouse(uint flags,int delta) { return new Input{type=INPUT_MOUSE,data=new InputUnion{mouse=new MouseInput{flags=flags,mouseData=unchecked((uint)delta)}}}; }
        private static void Send(Input[] input)
        {
            if(SendInput((uint)input.Length,input,Marshal.SizeOf(typeof(Input)))!=(uint)input.Length)
                throw new InvalidOperationException("Windows heeft de invoer geweigerd. Controleer het venster en de rechten.");
        }
    }
}



